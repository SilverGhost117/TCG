# AETHERCROWN: ASCENSION — Studio Engineering & C# Rules

> **Status:** v1.0 — Engineering Single Source of Truth  
> **Companion Document:** [`Docs/GDD_MASTER.md`](GDD_MASTER.md)  
> **Target Runtime:** Unity (C# 9.0 / `.NET Standard 2.1`) & Headless `.NET` Simulation

---

## 1. Architectural Mandate: Core vs. Unity Separation

**Aethercrown: Ascension** enforces a strict, compiler-verified boundary between deterministic simulation logic and Unity presentation code. This guarantees that the Unity client, automated unit tests, AI/MCTS bots, and headless balance simulators execute the **exact same rules engine**.

### 1.1 Assembly Boundaries

| Assembly | Path | Target / Constraints | Allowed References | Responsibilities |
| :--- | :--- | :--- | :--- | :--- |
| **`Aethercrown.Core`** | `Assets/_Project/Core/Aethercrown.Core.asmdef` | Pure C#, `.NET Standard 2.1`, **`noEngineReferences: true`** | .NET Standard 2.1 BCL only | `CardData`, `CardDatabase`, `CardInstance`, `GameState`, `PlayerState`, `TurnPhaseMachine`, `EffectTriggerStack`, `DeckValidator`, `CardCsvImporter`, deterministic RNG, `PlayerAction`, `GameEvent`. |
| **`Aethercrown.Unity`** | `Assets/_Project/Unity/Aethercrown.Unity.asmdef` | Unity Runtime (`noEngineReferences: false`) | `Aethercrown.Core`, UnityEngine | `MonoBehaviour` controllers, UI views, animations, VFX, audio, `ScriptableObject` card mirrors (`CardDefinitionAsset`, `CardDatabaseAsset`), runtime asset/CSV loaders. |
| **`Aethercrown.Editor`** | `Assets/_Project/Editor/Aethercrown.Editor.asmdef` | Unity Editor only (`includePlatforms: ["Editor"]`) | `Aethercrown.Core`, `Aethercrown.Unity`, UnityEditor | CSV-to-ScriptableObject importers, asset validation menus, custom Inspectors, build-time schema checks. |
| **`Aethercrown.Tests`** | `Assets/_Project/Tests/Aethercrown.Tests.asmdef` | EditMode NUnit (`includePlatforms: ["Editor"]`, **`noEngineReferences: true`**) | `Aethercrown.Core`, `nunit.framework.dll` | Pure C# unit tests for CSV import, schema validation, deck legality, simulation rules, and determinism. |

### 1.2 Hard Boundary Rules

1. **Zero `UnityEngine` / `UnityEditor` in Core:** `Aethercrown.Core` MUST NEVER contain `using UnityEngine;`, `using UnityEditor;`, `Debug.Log`, `Vector2/3`, `ScriptableObject`, `MonoBehaviour`, `TextAsset`, or `UnityEngine.Random`. This is enforced by `"noEngineReferences": true` in `Aethercrown.Core.asmdef`.
2. **One-Way Dependency Flow:**
   ```text
   Aethercrown.Editor ──► Aethercrown.Unity ──► Aethercrown.Core
   Aethercrown.Tests  ─────────────────────────► Aethercrown.Core
   ```
   `Aethercrown.Core` MUST NEVER reference `Aethercrown.Unity` or `Aethercrown.Editor`.
3. **Command / Event Rule for Presentation:** Code in `Aethercrown.Unity` MUST NEVER mutate `GameState`, `PlayerState`, or `CardInstance` directly. All player intent flows into `Aethercrown.Core` as immutable `PlayerAction` commands; presentation reacts solely to the resulting `GameEvent` stream and read-only state projections.
4. **No Duplicate Rules Logic:** Parsing, validation, deck legality, and combat/evolution rules live exclusively in `Aethercrown.Core`. Unity and Editor classes are thin adapters.

---

## 2. C# Coding Standards

### 2.1 Language & Runtime Compatibility

- **Target API:** `.NET Standard 2.1` with **C# 9.0** syntax (ensuring clean compilation across Unity 2022.3 LTS, Unity 6, and modern `.NET` SDKs).
- **Namespaces:** Use block-scoped namespaces (`namespace Aethercrown.Core.Cards { ... }`) for universal C# 9.0 / Unity compatibility. Match folder hierarchy beneath the assembly root.
- **Immutability on `.NET Standard 2.1`:** Prefer `sealed class` or `readonly struct` with constructor initialization and getter-only properties over `record` / `init` accessors (avoids missing `IsExternalInit` metadata issues on `.NET Standard 2.1`).
- **Defensive Copying:** Static definitions (`CardData`, `CardStateData`, `CardDatabase`) MUST be deeply immutable. Copy incoming collections into private arrays and expose them via `IReadOnlyList<T>` or `IReadOnlyDictionary<TKey, TValue>`.

### 2.2 Determinism, Precision & Culture Invariance

- **Integer-Only Rules Math:** Never use `float`, `double`, or `decimal` for gameplay mechanics (Mana, Attack, Health, Countdown, SoulCount, Rally, Attune). Use 32-bit `int` arithmetic with explicit clamping.
- **Culture Invariance:** Always pass `CultureInfo.InvariantCulture` when parsing or formatting numbers (e.g., `int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)`).
- **Explicit String Comparisons:** Always specify `StringComparison.Ordinal` (or `StringComparison.OrdinalIgnoreCase` only when explicitly required by spec). Never rely on locale-dependent comparisons.
- **Deterministic Iteration Order:** Never depend on `Dictionary<TKey, TValue>` or `HashSet<T>` iteration order for gameplay outcomes, trigger ordering, or error reporting. Use indexed arrays/lists (e.g., Board `Slot 0 -> 4`) or sort explicitly with `StringComparer.Ordinal`.

### 2.3 Null Safety, Error Handling & Allocations

- **No Silent Failures:** Validate constructor and public method inputs explicitly (`ArgumentNullException`, `ArgumentOutOfRangeException`).
- **Structured Validation Over Exceptions:** Expected domain failures (CSV schema errors, illegal deck configurations, invalid `PlayerAction` commands) MUST return structured result objects (`CardCsvImportResult`, `DeckValidationResult`, etc.) containing typed error codes, context, and human-readable messages—not thrown exceptions.
- **Never Return `null` Collections:** Return `Array.Empty<T>()` when a collection has zero elements.
- **Hot-Path Allocation Discipline:** Avoid LINQ (`System.Linq`), closures, and boxing inside simulation hot paths (`TurnPhaseMachine`, `EffectTriggerStack`, `GameState.DeepClone()`). LINQ is acceptable in cold paths such as Editor scripts, CSV import tooling, and unit tests.
- **Documentation:** All `public` types, methods, properties, and enum members MUST have concise XML doc comments (`/// <summary>`). Preserve existing unrelated comments and docstrings when editing files.

---

## 3. Deterministic RNG Rules

Every match in **Aethercrown: Ascension** MUST be 100% reproducible from its initial decklists, `MatchSeed`, and sequence of `PlayerAction` commands.

### 3.1 Forbidden Sources of Non-Determinism in `Aethercrown.Core`

The following APIs are **strictly prohibited** inside `Aethercrown.Core`:
- `UnityEngine.Random`
- `System.Random` (including `new System.Random()` and `Random.Shared`—its internal algorithm can vary across .NET runtimes)
- `System.DateTime.Now`, `DateTime.UtcNow`, `Environment.TickCount`, `Stopwatch`
- `System.Guid.NewGuid()`
- `object.GetHashCode()` / `string.GetHashCode()` (randomized per process in modern .NET)
- Multithreaded race conditions or unseeded parallel execution inside match resolution

### 3.2 Mandatory `IRandomProvider` Contract

All stochastic operations (turn-order coin flip, deck shuffling, mulligan re-shuffles, random target selection) MUST go through an injected `IRandomProvider` stored on `GameState`:

```csharp
namespace Aethercrown.Core.Random
{
    public interface IRandomProvider
    {
        /// <summary>Returns a deterministic integer in [minInclusive, maxExclusive).</summary>
        int NextInt(int minInclusive, int maxExclusive);

        /// <summary>Returns an exact state copy so GameState.DeepClone() produces identical rollouts.</summary>
        IRandomProvider Clone();
    }
}
```

### 3.3 Implementation & Shuffle Rules

1. **Fixed Cross-Platform Algorithm:** Use an explicit, self-contained PRNG implementation in `Aethercrown.Core` (e.g., `Xoshiro256**` seeded via `SplitMix64` from `MatchSeed`) so `.NET 8/10`, Mono, and IL2CPP produce bit-for-bit identical sequences.
2. **Serializable & Cloneable State:** The PRNG's internal state words MUST be serializable and deep-cloneable (`Clone()`) for replays, reconnects, and AI/MCTS tree search.
3. **Fisher-Yates Shuffle Only:** Deck and mulligan shuffles MUST use an in-place Fisher-Yates shuffle iterating `i` from `count - 1` down to `1`, swapping `list[i]` with `list[rng.NextInt(0, i + 1)]`. Never shuffle via `OrderBy(_ => rng.Next())`.

---

## 4. Naming Conventions

### 4.1 C# Identifiers

| Construct | Convention | Example |
| :--- | :--- | :--- |
| Assemblies & Namespaces | `PascalCase` prefixed with `Aethercrown.` | `Aethercrown.Core.Import` |
| Classes, Structs, Enums | `PascalCase` | `CardData`, `KeywordEntry`, `Faction` |
| Interfaces | `IPascalCase` | `IRandomProvider`, `ICardRepository` |
| Methods, Properties, Events | `PascalCase` | `ImportFromString`, `BaseState`, `ManaCost` |
| Constants & `static readonly` | `PascalCase` | `RequiredDeckSize`, `MaxManaCost` |
| Private / Protected Fields | `_camelCase` | `_cardsById`, `_cardDefinitions` |
| Unity `[SerializeField]` Fields | `_camelCase` (private) | `[SerializeField] private string _cardId;` |
| Parameters & Locals | `camelCase` | `csvContent`, `mainFaction`, `lineNumber` |
| Booleans | `Is*`, `Has*`, `Can*`, `Should*` | `IsToken`, `CanEvolve`, `HasKeyword` |
| Generic Type Parameters | `T` or `TDescriptiveName` | `TEvent`, `TKey` |

### 4.2 Files, Folders & Unity Assets

- **C# Files:** One primary top-level type per file; filename MUST match type name exactly (`CardData.cs`, `DeckValidator.cs`).
- **Project Root:** All custom project assets live under `Assets/_Project/`:
  - `Assets/_Project/Core/` — Pure C# simulation & data engine (`Aethercrown.Core`)
  - `Assets/_Project/Unity/` — MonoBehaviours, UI scripts, ScriptableObject definitions (`Aethercrown.Unity`)
  - `Assets/_Project/Editor/` — Unity Editor tools and importers (`Aethercrown.Editor`)
  - `Assets/_Project/Tests/` — Automated EditMode / Core unit tests (`Aethercrown.Tests`)
  - `Assets/_Project/ScriptableObjects/Cards/` — Generated `CardDefinitionAsset` assets (`<CardId>.asset`) and `CardDatabase.asset`
  - `Assets/_Project/Art/Cards/` — Base (`<CardId>.png`) and Evolved (`<CardId>_evo.png`) 3:4 card portraits
  - `Assets/_Project/Prefabs/` — Reusable prefabs prefixed with `PF_` (e.g., `PF_CardView.prefab`)
  - `Assets/_Project/Scenes/` — Unity scenes in `PascalCase` (e.g., `Boot.unity`, `Match.unity`)
- **Card IDs (per GDD Section 7.3):**
  - Collectible cards: `<3-letter Faction>_<3-digit Num>` (`SOL_001`, `UMB_012`, `SYL_003`, `PYR_008`, `AST_005`, `NEU_004`).
  - Token cards (`IsToken = TRUE`): `<3-letter Faction>_T<2-or-3-digit Num>` (`SOL_T01`, `UMB_T02`).
  - Faction prefixes: `SOL` (Solara), `UMB` (Umbral), `SYL` (Sylvan), `PYR` (Pyroclast), `AST` (Astral), `NEU` (Neutral).
- **Art Asset Keys:** `Art/Cards/<CardId>` for Base art; Evolved art automatically resolves to `<ArtAssetPath>_evo`.

---

## 5. Data Pipeline & Testing Discipline

1. **Single Source of Truth for Cards:** `Docs/CARD_DATABASE.csv` (UTF-8 without BOM, RFC 4180 CSV, exact 20-column schema from GDD Section 7.3) is the authoritative card catalog. Any field containing commas—including multi-argument DSL scripts such as `"OnPlay:Summon(SOL_T01,1)"` or `"OnEvolve:BuffAllAllies(1,1)"`—MUST be RFC 4180 double-quoted. Never hand-edit generated `.asset` files under `Assets/_Project/ScriptableObjects/Cards/`; always edit the CSV and re-run the importer.
2. **Fail Loudly on Schema Drift:** Any missing `CardId`, duplicate `CardId`, invalid enum value, out-of-range `ManaCost` (`< 0` or `> 10`), illegal non-unit Evolution fields, or RFC 4180 syntax error MUST fail import with line number, column name, and error code.
3. **Mandatory Core Test Coverage:** Every new Core model, parser, validator, or rule mechanic MUST ship with NUnit tests in `Assets/_Project/Tests/` that run cleanly both inside Unity Test Framework (EditMode) and in headless `.NET` test runs.
