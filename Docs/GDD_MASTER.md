# AETHERCROWN: ASCENSION — Master Game Design Document (GDD)

> **Status:** v1.0 — Studio Single Source of Truth  
> **Engine:** Unity (C#) | **Genre:** High-Fantasy Digital TCG / Deckbuilder  
> **Consumers:** Lead Designer, Google Antigravity (Unity C# Engineering), Meta Muse (Card Database & Balance Simulation)

---

## 1. High-Level Game Vision

**Aethercrown: Ascension** *(working title)* is a fast, tactical high-fantasy digital trading card game built in Unity (C#). Matches combine a smooth, land-free automatic mana curve with a decisive mid-game **Evolution** system that rewards tempo swings, board-control pivots, and turn-order mastery.

- **Setting:** The fractured high-fantasy realm of **Aethelgard**, where five Sovereign Factions contest shards of the shattered World-Spire—the arcane source of **Evolution**.
- **Core Pillar 1 — Zero-Friction Resource Curve:** Automatic +1 Max Mana per turn up to 10; full refill every turn. No mana/land cards in decks.
- **Core Pillar 2 — Mid-Game Evolution Swings:** Limited **Evolution Points (EP)** unlock mid-match (with going-second compensation), upgrading units with boosted stats, immediate unit-combat impact (`Rush`), and triggered `OnEvolve` abilities.
- **Core Pillar 3 — Deep Faction Modularity:** **5 Main Factions**, each supporting **3 distinct Sub-Faction Archetypes** (15 total), freely combinable within the same Main Faction alongside a Neutral card pool.

---

## 2. Core Match Rules

### 2.1 Deck Construction
| Parameter | Rule |
| :--- | :--- |
| **Deck Size** | Exactly **40 cards** |
| **Faction Eligibility** | **1 Main Faction** + **Neutral** cards (all 3 Sub-Factions within the chosen Main Faction may be mixed freely) |
| **Copy Limit** | Maximum **3 copies** per unique `CardId` (applies uniformly across Common, Rare, Epic, and Legendary) |
| **Tokens** | Cards with `IsToken = TRUE` cannot be placed in decks; they are generated exclusively by card effects |

### 2.2 Player Health & Win/Loss Conditions
| Parameter | Rule |
| :--- | :--- |
| **Starting Leader HP** | **20 HP** (also default Max HP unless increased by an explicit effect) |
| **Standard Victory** | Reduce the opponent's Leader HP to `<= 0` |
| **Empty Deck Loss (Reaper Rule)** | If a player is required to draw a card when their Deck contains `0` cards, that player immediately loses the match |
| **Simultaneous Loss** | If both Leaders reach `<= 0 HP` within the same atomic effect resolution, the match ends in a **Draw** |

### 2.3 Game Zones & Capacity Limits
| Zone | Limit | Overflow / Edge-Case Behavior |
| :--- | :--- | :--- |
| **Board (Battlefield)** | **5 slots** per player (`Slot 0..4`, left-to-right play order) | Players cannot manually play a Unit/Relic onto a full board. Effect-summoned tokens/units that exceed 5 slots are **Fizzled/Banished** (no `OnPlay`, no `OnDeath`, no Graveyard count). |
| **Hand** | **9 cards** max | Any card drawn or added to hand while at `9/9` is immediately **Burned** (sent to Graveyard; increments Graveyard count, does **not** trigger `OnDiscard`). |
| **Deck** | 40 at match start (no upper cap from shuffles) | Ordered stack; shuffled upon match start, mulligan, or shuffle effects. |
| **Graveyard (Crypt)** | Unlimited | Stores destroyed Units, resolved Spells, expired Relics, discarded cards, and burned cards. Increments `SoulCount`. |
| **Banished (Void)** | Unlimited | Removed from play entirely. Does **not** trigger `OnDeath` and does **not** increment `SoulCount`. |

### 2.4 Turn Order, Opening Hand & Mulligan
1. **Turn Order:** Fair 50/50 coin flip assigns **Player 1 (Going First)** and **Player 2 (Going Second)**.
2. **Opening Draw:** Both players draw **3 cards**.
3. **Mulligan Step:** Both players simultaneously select `0` to `3` cards to replace. Replaced cards are temporarily set aside, replacements are drawn from the remaining deck, and the set-aside cards are then shuffled back into the deck (guarantees players cannot immediately redraw the exact card copies they mulliganed).
4. **Turn 1 Draw Compensation:**
   - **Player 1 (Turn 1):** Draws **1 card** during `DrawPhase` (begins Turn 1 Main Phase with **4 cards**).
   - **Player 2 (Turn 1):** Draws **2 cards** during `DrawPhase` (begins Turn 1 Main Phase with **5 cards**).
   - **Turn 2+:** Both players draw **1 card** per `DrawPhase`.

### 2.5 Exact Turn Phases
Every turn executes deterministically through five sequential phases:

1. **`TurnStartPhase`**
   - Increment active player's `TurnNumber` (`1, 2, 3...`).
   - Reset per-turn flags: `HasManuallyEvolvedThisTurn = false`, `CardsPlayedThisTurn = 0`, unit `AttacksUsedThisTurn = 0`, and clear Summoning Sickness on units controlled since the previous turn.
   - Advance active player's `Relic` Countdown timers by `1` (destroy & trigger `OnDeath` if Countdown reaches `0`).
   - Push and resolve all active player `OnTurnStart` triggers (left-to-right `Slot 0 -> 4`).
2. **`ManaPhase`**
   - Increase active player's `MaxMana` by `+1` (capped at `10`).
   - Refill `CurrentMana = MaxMana`.
3. **`DrawPhase`**
   - Active player draws `1` card (`2` cards if Player 2 on Turn 1).
   - Evaluate Empty Deck Loss or Hand Limit Burn (`> 9`).
   - Push and resolve `OnDraw` triggers.
4. **`MainPhase`** *(Interleaved Card Play, Evolution, and Combat)*
   - Active player has full action priority and may perform any legal sequence of:
     - **Play Card:** Pay `ManaCost` for a Unit, Spell, or Relic (requires open board slot for Unit/Relic and valid targets if mandatory).
     - **Manual Evolution:** Spend `1 EP` to evolve an eligible allied Unit (max 1 manual Evolution per turn once unlocked).
     - **Declare Attack:** Command a ready allied Unit (`AttacksUsedThisTurn < MaxAttacksPerTurn` and not restricted by Summoning Sickness) to attack an eligible enemy Unit or the enemy Leader (must respect `Ward` and `Stealth`).
     - **End Turn:** Voluntarily pass turn (or forced on turn timer expiration).
   - After every single action, the `EffectTriggerStack` resolves completely and state-based death checks run before the next action is accepted.
5. **`TurnEndPhase`**
   - Push and resolve all active player `OnTurnEnd` triggers (left-to-right `Slot 0 -> 4`).
   - Expire all `"Until end of turn"` modifiers.
   - Perform final state-based death and win-condition checks, then transition active turn to the opponent.

---

## 3. Automatic Mana Curve Rules

- **Resource Name:** Mana *(lore: Aether)*.
- **Starting State:** Both players begin Match Setup at `0/0` Mana.
- **Per-Turn Progression:** During each player's `ManaPhase`, `MaxMana = Min(MaxMana + 1, 10)` and `CurrentMana = MaxMana`.
- **No Carryover:** Unspent `CurrentMana` is cleared when the turn ends and does not bank into future turns.
- **Mana Ramp Cap Rule:** Card effects that permanently grant `+1 MaxMana` cannot exceed the hard cap of `10`. Unless a card specifies an alternate bonus at `10 MaxMana`, excess permanent ramp is a no-op.
- **Temporary Mana / Cost Reduction:** Temporary Mana (e.g., `+1 Mana this turn`) may temporarily bring `CurrentMana` up to `10` (cannot exceed `10`). Card cost reductions have a floor of `0 Mana`.

---

## 4. Signature Mechanic: Evolution

Evolution is the central mid-game pivot mechanic, designed both to create dramatic board comebacks and to offset First-Player Advantage.

### 4.1 Unlock Timing & Evolution Point (EP) Pools
| Player | Evolution Unlock Turn | Starting Evolution Points (EP) | Manual Evolves Per Turn |
| :--- | :---: | :---: | :---: |
| **Player 1 (Going First)** | **Turn 5** | **2 EP** | Max **1** |
| **Player 2 (Going Second)** | **Turn 4** | **3 EP** | Max **1** |

- **EP Cap:** A player's current EP cannot exceed their starting maximum (`2` for P1, `3` for P2) unless a card explicitly increases Max EP.
- **Auto-Evolution Effects:** Card effects that *"Evolve this unit"* or *"Evolve an allied unit"* without stating *"using an Evolution Point"* are **free**: they do **not** spend EP, do **not** require Evolution to be unlocked yet, and do **not** consume the 1-per-turn manual Evolution allowance. They still trigger `OnEvolve` and `OnAllyEvolve`.

### 4.2 Eligibility & Stat Scaling
- **Eligible Target:** Any allied Unit currently on the battlefield with `IsEvolved == false` (including a unit summoned on the current turn).
- **One-Time Upgrade:** An Evolved unit (`IsEvolved == true`) cannot be evolved a second time.
- **Standard Stat Buff:** Default Evolution grants **`+2 Attack / +2 Health`**, explicitly authored per card in `Docs/CARD_DATABASE.csv` via `EvoAttack` and `EvoHealth`.
  - **Damage Preservation:** Evolving increases both `MaxHealth` and `CurrentHealth` by the health delta (`EvoHealth - BaseHealth`). Example: a `3/3` damaged down to `3/1` that receives `+2/+2` becomes a `5/3` (with `5` MaxHealth).
  - **Utility Stat Budgets:** Units with high-value `OnEvolve` effects (board clears, tutors, token floods) use reduced evolution stat gains (`+1/+1` or `+0/+0`) explicitly encoded in `EvoAttack` / `EvoHealth`.

### 4.3 Immediate Board Impact (Evolution Rush)
- **Built-In `Rush`:** Evolving immediately grants the unit **`Rush`**, allowing it to ignore Summoning Sickness and attack an **enemy Unit** on the turn it was played.
- **Leader Attack Restriction:** Evolution alone does **not** grant `Haste`. A unit played this turn and evolved still cannot attack the enemy Leader unless it already possesses `Haste` (Base or Evolved).
- **Attack Persistence:** Evolving a unit that has already attacked this turn does **not** reset `AttacksUsedThisTurn`.

### 4.4 `OnEvolve` Resolution Priority
When an Evolution is declared, the engine executes these steps atomically in exact order:
1. Validate legality (active player's `MainPhase`, unit `IsEvolved == false`, and if manual: `TurnNumber >= UnlockTurn`, `CurrentEP >= 1`, `HasManuallyEvolvedThisTurn == false`).
2. Deduct `1 EP` and set `HasManuallyEvolvedThisTurn = true` (if manual).
3. Select required `OnEvolve` target(s) if the evolved unit has a targeted `OnEvolve` effect (if no valid targets exist, evolution is still legal and the targeted clause fizzles).
4. Transition unit to `IsEvolved = true`, apply `EvoAttack`/`EvoHealth` deltas, attach `Rush` + `EvoKeywords`, and swap active passive abilities to Evolved versions.
5. Push the evolving unit's own **`OnEvolve`** trigger onto `EffectTriggerStack` first.
6. Scan the board and push any reactive **`OnAllyEvolve`** triggers (active player `Slot 0 -> 4`) followed by any **`OnEnemyEvolve`** triggers (opponent `Slot 0 -> 4`).
7. Drain `EffectTriggerStack` completely (LIFO or FIFO queue—see Section 6.3, deterministic FIFO queue per trigger wave), running state-based death checks (`CurrentHealth <= 0`) and resolving resulting `OnDeath` triggers before returning input control to the active player.

---

## 5. Universal Keyword & Trigger Lexicon

### 5.1 Combat & Persistent Keywords
| Keyword | Exact Rule |
| :--- | :--- |
| **`Ward`** | Enemy units must attack a unit with `Ward` before attacking non-Ward units or the Leader. |
| **`Rush`** | May attack enemy **Units** on the turn it enters play. Cannot attack the enemy Leader until the following turn. |
| **`Haste`** | May attack enemy **Units or the enemy Leader** on the turn it enters play. |
| **`Barrier`** | Negates the next single instance of damage (`> 0`) dealt to this unit, then removes `Barrier`. |
| **`Bane`** | Any unit dealt combat or effect damage (`> 0`) by this unit is immediately destroyed (blocked if `Barrier` reduces damage to `0`). |
| **`Drain`** | Whenever this unit deals damage during your turn, heal your Leader for that exact amount. |
| **`Stealth`** | Cannot be targeted by attacks or enemy spells/abilities. Loses `Stealth` immediately after attacking or dealing damage. |
| **`Countdown X`** | *(Relics only)* Enters play with `BaseHealth = X`. Loses `1` Countdown each `TurnStartPhase`; when it hits `0`, it is destroyed and triggers `OnDeath`. |

### 5.2 Standard Trigger Hooks
`OnPlay` (only when played from hand) · `OnSummon` (whenever entering board from hand or effect) · `OnEvolve` · `OnAttack` · `OnDamage` · `OnDeath` · `OnTurnStart` · `OnTurnEnd` · `OnSpellCast` · `OnAllyEvolve`

---

## 6. The 5 High-Fantasy Factions & 15 Sub-Faction Archetypes

### Faction 1: Solara Dominion
- **Theme & Palette:** Radiant paladins, sky-knights, cathedral vanguard, solar clerics (*Gold, Ivory, Sun-Amber*).
- **Core Mechanical Identity:** Disciplined board presence, token generation, defensive walls (`Ward`/`Barrier`), and team-wide stat buffs.
- **Signature Keyword — `Rally X`:** Activates enhanced effects once you have summoned at least `X` allied units during the current match (`PlayerState.TotalUnitsSummoned >= X`).
- **Unique Evolution Identity (*Valor Surge*):** Solara Evolutions radiate outward—buffing adjacent or all allied units, summoning reinforcements `OnEvolve`, and unlocking free **Auto-Evolves** once high `Rally` counts are achieved.

| Sub-Faction Archetype | Playstyle | Core Loop |
| :--- | :--- | :--- |
| **1A. Dawnblade Vanguard** | Aggro / Wide Tempo | Floods slots with 1/1 Squire & 2/2 Knight tokens to hit `Rally` early and close games with board-wide buffs. |
| **1B. Aegis Citadel** | Midrange / Ward Control | Builds layered `Ward` + `Barrier` fortresses that punish enemy trades and scale armored juggernauts. |
| **1C. Radiant Choir** | Sustain / Heal Control | Converts Leader healing triggers into unit buffs, card draw, and radiant burn damage. |

---

### Faction 2: Umbral Covenant
- **Theme & Palette:** Lich lords, bone legions, crimson blood-nobles, soul reapers (*Obsidian Violet, Ghostly Emerald, Crimson*).
- **Core Mechanical Identity:** Treats the Graveyard (`SoulCount`) and Leader HP as expendable resources; excels at `OnDeath` recursion and `Bane`/`Drain` swings.
- **Signature Keyword — `Soulcraft X`:** Optionally spends `X` from `PlayerState.SoulCount` (Graveyard energy counter) to execute a stronger effect; players may decline Soulcraft to bank Souls for higher-value payoffs (aborting the gated clause while preserving independent clauses), while automated/headless actions default to accepting when affordable.
- **Unique Evolution Identity (*Dark Pact*):** Umbral Evolutions convert fodder or `SoulCount` into massive tempo reversals—sacrificing an ally to wipe enemies, reanimating dead high-cost units, or gaining `Drain` to recover spent HP.

| Sub-Faction Archetype | Playstyle | Core Loop |
| :--- | :--- | :--- |
| **2A. Ossuary Legion** | Deathrattle / Reanimate | Chains sticky `OnDeath` units and cheats dead high-cost undead back onto the board. |
| **2B. Crimson Court** | Self-Damage / Drain Aggro | Pays own Leader HP for over-statted vampires and burst spells, then stabilizes via evolved `Drain` swings. |
| **2C. Grim Harvest** | Sacrifice / Soul-Burn Control | Rapidly sacrifices tokens to stockpile `SoulCount` for devastating `Soulcraft` board clears and lethal finishers. |

---

### Faction 3: Sylvan Conclave
- **Theme & Palette:** Ancient druids, mischievous fae, stag riders, living world-tree titans (*Emerald Green, Sunlit Moss, Amber*).
- **Core Mechanical Identity:** High card-velocity turns, hand-bounce mechanics, cheap `1/1` Spirit tokens, Mana ramp, and flexible combo lines.
- **Signature Keyword — `Flourish X`:** Triggers bonus effects if you have played at least `X` other cards earlier this turn (`PlayerState.CardsPlayedThisTurn >= X`).
- **Unique Evolution Identity (*Wild Bloom*):** Sylvan Evolutions fuel combo turns—generating 0–1 cost Spirit tokens, bouncing key `OnPlay` allies back to hand, refunding Mana, or restoring `+1 EP` on late-game Elders.

| Sub-Faction Archetype | Playstyle | Core Loop |
| :--- | :--- | :--- |
| **3A. Fae Zephyr** | Bounce / Combo Aggro | Generates cheap tokens and bounces `Haste` / `OnPlay` fae repeatedly to trigger `Flourish` burst turns. |
| **3B. Groveborn Titans** | Ramp / Big Midrange | Accelerates `MaxMana` early to deploy towering treants and primal beasts turns ahead of schedule. |
| **3C. Thornweaver Circle** | Tempo-Lock / Poison Control | Combines `Bane` thorns, enemy attack-locks, and hand-size scaling to dismantle board-centric decks. |

---

### Faction 4: Pyroclast Empire
- **Theme & Palette:** Dragonkin warlords, volcano runesmiths, molten berserkers, phoenixes (*Molten Red, Volcanic Orange, Charcoal*).
- **Core Mechanical Identity:** Explosive power spikes, direct spell/effect burn, oversized threats, and reckless discard/self-ping aggression.
- **Signature Keyword — `Apex`:** Activates enhanced effects whenever your `MaxMana >= 7` (the Empire's late-game awakened state).
- **Unique Evolution Identity (*Cataclysmic Break*):** Pyroclast Evolutions prioritize sheer lethal pressure—dealing AoE or Leader burn `OnEvolve`, using aggressive `+3/+1` stat skews, and unlocking secondary `Apex` destruction effects.

| Sub-Faction Archetype | Playstyle | Core Loop |
| :--- | :--- | :--- |
| **4A. Cinderwing Brood** | Ramp / Dragon Finisher | Rushes toward `Apex` (7+ Mana) to unleash massive flying dragons with `Haste` and board-clearing flames. |
| **4B. Emberforge Arsenal** | Burn / Discard Aggro | Discards cards for tempo bursts, chaining direct face/unit damage to end games before Turn 7. |
| **4C. Obsidian Vanguard** | Enrage / Self-Ping Midrange | Deals minor ping damage to its own armored units to awaken massive Attack buffs and cleave strikes. |

---

### Faction 5: Astral Sanctum
- **Theme & Palette:** Chronomancers, star-seers, arcane artificers, celestial golems (*Sapphire Blue, Astral Silver, Violet Starlight*).
- **Core Mechanical Identity:** Spell chains, Countdown Relics, hand-charging payoffs, deck manipulation, and inevitability combos.
- **Signature Keyword — `Attune`:** Cards in your hand with `Attune` gain `+1 Attune Charge` whenever you cast a Spell, either reducing their `ManaCost` by `1` (down to `0`) or amplifying their printed effect value.
- **Unique Evolution Identity (*Starlight Resonance*):** Astral Evolutions act as engine multipliers—drawing/copying spells, triggering extra `Attune` pulses across your hand, or accelerating Relic Countdowns rather than relying on brute stats.

| Sub-Faction Archetype | Playstyle | Core Loop |
| :--- | :--- | :--- |
| **5A. Starweaver Order** | Spell-Slinger / Attune Combo | Chains cantrips and removal to charge `Attune` finishers in hand for explosive mid-to-late swing turns. |
| **5B. Clockwork Foundry** | Relic / Construct Midrange | Plays Countdown Relics and modular constructs that generate synergistic mechanical tokens and deck shuffles. |
| **5C. Chrono Spire** | Control / Inevitability | Stalls with freezes, bounces, and scry/tutoring until assembling an unstoppable late-game Astral win condition. |

---

### Neutral Pool
- **Role:** Cross-faction curve fillers, tech answers (e.g., Relic removal, `Ward` breakers, anti-aggro heals), and universal Evolution payoff cards accessible to all 5 Factions.

---

## 7. High-Level C# Architecture & Data Blueprint

### 7.1 Architectural Mandate: Pure C# Simulation Core vs. Unity Presentation
To allow **Meta Muse** (balance simulation / headless batch testing) and **Google Antigravity** (Unity gameplay client) to share the exact same rules engine:
- **`CoreSimulation` Assembly (`Aethercrown.Core`):** 100% pure C# (`.NET Standard 2.1`, **zero `UnityEngine` references**). Deterministic RNG seeded per match (`MatchSeed`), serializable state snapshots, and event-stream output.
- **`UnityPresentation` Assembly (`Aethercrown.Unity`):** Consumes `GameEvent` streams emitted by `CoreSimulation` to animate cards, VFX, audio, camera shake, and UI prompts. Never mutates `GameState` directly—only submits `PlayerAction` commands.

### 7.2 Modular System Boundaries

1. **`CardData` & `CardInstance` (Static Definition vs. Live Match Entity)**
   - **`CardData` (Immutable Blueprint):** Loaded once from `Docs/CARD_DATABASE.csv` (and optionally mirrored to Unity `ScriptableObject` assets for Inspector preview). Holds identity (`CardId`, `Faction`, `SubFaction`, `CardType`, `Rarity`, `IsToken`), `ManaCost`, **Base State** (`BaseAttack`, `BaseHealth`, `BaseKeywords`, `BaseEffectScript`, `BaseCardText`), **Evolved State** (`EvoAttack`, `EvoHealth`, `EvoKeywords`, `EvoEffectScript`, `EvoCardText`), and Art references (`ArtPromptTag`, `ArtAssetPath`).
   - **`CardInstance` (Runtime Match Entity):** Unique `InstanceId`, `OwnerPlayerId`, reference to `CardData`, `CurrentZone`, `BoardSlotIndex`, `IsEvolved` boolean, `CurrentManaCost`, `CurrentAttack`, `CurrentHealth`, `MaxHealth`, `ActiveKeywords` bitmask/set, `AttuneCharges`, `AttacksUsedThisTurn`, `SummonedOnTurn`, and active temporary/permanent `StatModifier` list.

2. **`GameState` (Single Source of Truth for Match State)**
   - Holds `MatchSeed` + deterministic `IRandomProvider`, `ActivePlayerIndex` (`0` or `1`), `GlobalTurnCount`, `CurrentPhase`, `MatchResult` (`Ongoing`, `Player1Win`, `Player2Win`, `Draw`), and two `PlayerState` objects.
   - **`PlayerState`:** `LeaderHealth`, `MaxLeaderHealth`, `CurrentMana`, `MaxMana`, `CurrentEP`, `MaxEP`, `EvoUnlockTurn`, `HasManuallyEvolvedThisTurn`, `TurnNumber`, `CardsPlayedThisTurn`, `TotalUnitsSummoned` *(Rally)*, `SoulCount` *(Soulcraft)*, and zone collections (`Deck`, `Hand`, `Board[5]`, `Graveyard`, `Banished`).
   - Provides a `DeepClone()` capability so AI/MCTS bots and Meta Muse balance simulators can branch and roll out simulations safely.

3. **`TurnPhaseMachine` (Action Validator & Phase Controller)**
   - Owns the strict phase lifecycle (`TurnStart -> Mana -> Draw -> Main -> TurnEnd`).
   - Exposes `ValidateAction(GameState, PlayerAction)` and `ExecuteAction(GameState, PlayerAction) -> List<GameEvent>`.
   - Handles action types: `SubmitMulligan`, `PlayCard`, `EvolveUnit`, `DeclareAttack`, `EndTurn`, `Concede`.
   - Enforces all invariants (Mana check, Board 5-slot cap, EP unlock turn & 1/turn manual limit, `Ward`/`Stealth` attack legality, Summoning Sickness vs. `Rush`/`Haste`).

4. **`EffectTriggerStack` (Deterministic Trigger & Resolution Queue)**
   - Manages nested triggers without infinite recursion (hard depth safeguard, e.g., max 64 nested resolutions).
   - Uses **Wave-Based FIFO Resolution**: when an event fires (e.g., `OnEvolve` or `CombatDamage`), all simultaneously triggered effects are collected in deterministic order (Active Player `Slot 0 -> 4`, then Opponent `Slot 0 -> 4`), appended to the queue, and resolved in order.
   - Executes **State-Based Checks** between resolution waves: moves any unit with `CurrentHealth <= 0` to Graveyard, increments `SoulCount`, queues `OnDeath` triggers, and evaluates Leader HP `<= 0` / Empty Deck loss.
   - Parses and executes the structured DSL in `BaseEffectScript` / `EvoEffectScript` via a clean `EffectCommandRegistry` (avoiding brittle monolithic `switch` statements per card ID).

---

### 7.3 Exact Schema for `Docs/CARD_DATABASE.csv`

- **Encoding:** UTF-8 (no BOM), comma-separated (`,`), RFC 4180 double-quote escaping for text fields containing commas.
- **Multi-value Delimiter:** Pipe (`|`) inside `BaseKeywords`, `EvoKeywords`, `BaseEffectScript`, and `EvoEffectScript`.
- **Boolean Format:** `TRUE` or `FALSE`.

| # | Column Name | Type / Format | Description & Validation Rules |
| :---: | :--- | :--- | :--- |
| 1 | `CardId` | `string` (PK) | Unique immutable ID: `<3-letter Faction>_<3-digit Num>` (e.g., `SOL_001`, `UMB_012`, `NEU_004`; tokens use `_T` e.g., `SOL_T01`). |
| 2 | `CardName` | `string` | Display title (max 28 chars for card frame legibility). |
| 3 | `Faction` | `enum` | `Solara`, `Umbral`, `Sylvan`, `Pyroclast`, `Astral`, `Neutral`. |
| 4 | `SubFaction` | `enum` | Exact archetype name (e.g., `DawnbladeVanguard`, `OssuaryLegion`) or `Universal`. |
| 5 | `CardType` | `enum` | `Unit`, `Spell`, `Relic`. |
| 6 | `Rarity` | `enum` | `Common`, `Rare`, `Epic`, `Legendary`. |
| 7 | `IsToken` | `bool` | `TRUE` for uncollectible generated cards; `FALSE` for deckbuilder cards. |
| 8 | `ManaCost` | `int` | `0` to `10`. |
| 9 | `BaseAttack` | `int` | Base Attack for `Unit`; `0` for `Spell` and `Relic`. |
| 10 | `BaseHealth` | `int` | Base Health for `Unit`; Countdown value for `Relic` (or `0` if permanent); `0` for `Spell`. |
| 11 | `BaseKeywords` | `string` (`\|`-list) | Universal/Faction keywords active in Base state (e.g., `Ward\|Barrier`). Empty if none. |
| 12 | `BaseEffectScript` | `string` (`\|`-list) | Structured DSL triggers & actions (e.g., `OnPlay:Summon(SOL_T01,1)\|OnDeath:Draw(1)`). Empty if vanilla. |
| 13 | `BaseCardText` | `string` | Player-facing rules text for Base card frame. |
| 14 | `EvoAttack` | `int` | **Absolute** Attack value when Evolved (e.g., `4` for a `2/2` getting `+2/+2`); `0` for `Spell`/`Relic`. |
| 15 | `EvoHealth` | `int` | **Absolute** Health value when Evolved; `0` for `Spell`/`Relic`. |
| 16 | `EvoKeywords` | `string` (`\|`-list) | Keywords present while Evolved (`Rush` is auto-granted by engine; list retained + newly gained keywords, e.g., `Ward\|Drain`). |
| 17 | `EvoEffectScript` | `string` (`\|`-list) | Structured DSL triggers active on/after Evolution (e.g., `OnEvolve:DamageEnemyUnit(2)\|OnEvolve:BuffAllAllies(1,1)`). |
| 18 | `EvoCardText` | `string` | Player-facing rules text shown on Evolved state inspect. |
| 19 | `ArtPromptTag` | `string` | Concise visual subject descriptor fed into the Art Style Guide prompt template. |
| 20 | `ArtAssetPath` | `string` | Unity resource/addressable key (e.g., `Art/Cards/SOL_001`). Evolved art auto-resolves to `<ArtAssetPath>_evo`. |

#### Example CSV Header & Sample Row
```csv
CardId,CardName,Faction,SubFaction,CardType,Rarity,IsToken,ManaCost,BaseAttack,BaseHealth,BaseKeywords,BaseEffectScript,BaseCardText,EvoAttack,EvoHealth,EvoKeywords,EvoEffectScript,EvoCardText,ArtPromptTag,ArtAssetPath
SOL_001,Dawnblade Captain,Solara,DawnbladeVanguard,Unit,Rare,FALSE,3,2,3,Ward,OnPlay:Summon(SOL_T01,1),"Ward. On Play: Summon a 1/1 Squire.",4,5,Ward,OnEvolve:BuffAllAllies(1,1),"Ward. On Evolve: Give all other allied units +1/+1.","armored sun paladin raising golden broadsword on a sunlit citadel bridge",Art/Cards/SOL_001
SOL_T01,Sun Squire,Solara,DawnbladeVanguard,Unit,Common,TRUE,1,1,1,,,"",3,3,,,,"young squire holding an ivory kite shield and spear",Art/Cards/SOL_T01
```

---

## 8. 2D High-Fantasy Art Style Guide

### 8.1 Aesthetic Direction
- **Visual Style:** Lush, high-contrast **2D painterly high-fantasy TCG illustration** blending crisp anime-adjacent character readability (*Shadowverse*, *Granblue Fantasy*) with rich painterly brushwork and atmospheric lighting (*Magic: The Gathering*).
- **Composition & Safe Zones:**
  - **Aspect Ratio:** **`3:4` vertical portrait** (`1024 x 1365 px` master asset; board token crop uses upper-center `1:1` focal window).
  - **Focal Framing:** Character/subject centered in the upper-middle 60% of the canvas; leave top 15% clean sky/background for the Card Name & Mana badge, and keep the bottom 25% lower-detail/darker for card text readability.
  - **Readability at Scale:** Bold silhouette separation via bright rim lighting so cards remain instantly identifiable at small board-slot sizes (`~200 px` height).

### 8.2 Faction Palette & Motif Matrix
| Faction | Primary Palette | Lighting & Atmosphere | Recurring Visual Motifs |
| :--- | :--- | :--- | :--- |
| **Solara Dominion** | Burnished Gold, Warm Ivory, Sky Azure | Brilliant god-rays, golden hour rim light | Sunburst filigree, white marble citadels, winged haloes, banners |
| **Umbral Covenant** | Obsidian Violet, Spectral Teal, Blood Crimson | Eerie moonlight, under-lit necrotic glow | Cracked gothic crypts, floating bone chains, stained glass, mist |
| **Sylvan Conclave** | Lush Emerald, Warm Amber, Moss Gold | Dappled forest canopy sunbeams, glowing spores | Living gnarled roots, crystalline antlers, floating wisps, ruins |
| **Pyroclast Empire** | Molten Crimson, Volcanic Orange, Ash Black | Intense forge/magma glow, rising embers | Basalt spires, glowing magma runes, dragon scales, forged steel |
| **Astral Sanctum** | Deep Sapphire, Astral Silver, Violet Starlight | Ethereal starfield bloom, crisp cyan lens glow | Floating brass astrolabes, arcane constellation rings, crystal towers |
| **Neutral** | Slate Bronze, Parchment Cream, Steel Gray | Balanced daylight or overcast mountain haze | Ancient crossroads, weathered stone relics, mercenary cloaks |

### 8.3 Master Prompt Template (Base Card Art)
```text
High-fantasy digital trading card game illustration, 2D painterly anime-fantasy style,
[SUBJECT: ArtPromptTag], [FACTION MOTIFS & ARMOR/ATTIRE],
set in [FACTION ENVIRONMENT],
[FACTION COLOR PALETTE] color scheme, dramatic [FACTION LIGHTING],
crisp silhouette with luminous rim lighting, intricate hand-painted brushwork,
rich atmospheric depth, dynamic medium-shot composition framed for vertical 3:4 card portrait,
clean negative space in upper background, masterpiece fantasy concept art, ultra-detailed,
no text, no card frame, no borders, no watermarks, no signatures
```

### 8.4 Evolved Art Variant Prompt Modifier (`_evo`)
Append/replace the action & lighting clauses when generating the Evolved art variant:
```text
[BASE SUBJECT] in an ASCENDED EVOLVED FORM, surging with radiant golden-white Aether energy,
dramatic dynamic action pose, weapon/magic fully ignited with glowing arcane runes and floating embers,
intense volumetric backlighting, wind-swept cloak and hair, Dutch-angle heroic framing,
maximum visual intensity, same character design and faction palette as base form
```

### 8.5 Standard Negative Prompt
```text
3D render, CGI plastic, photorealistic photography, flat vector clip art, chibi, blurry,
muddy colors, cluttered unreadable silhouette, cropped head, extra limbs, distorted hands,
text, logo, UI frame, card border, watermark, signature, low resolution
```
