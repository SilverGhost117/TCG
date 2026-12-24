# Aethercrown: Ascension — Balance Report (Sprint 2)

> **Engine:** merged `Aethercrown.Core` (unmodified) + `Docs/CARD_DATABASE.csv` Starter Test Set
> **Tool:** `Tools/BalanceSim` (headless .NET 8, compiles `Assets/_Project/Core/**/*.cs` directly, zero Unity dependencies)
> **Run:** 2,500 AI-vs-AI matches (5×5 faction matrix, 100 matches per cell, exactly half with each faction going first), seed `20261224`, plus a 2,500-match replication at seed `777001`
> **Reproduce:** `dotnet run --project Tools/BalanceSim -- balance --matches-per-cell 100 --seed 20261224`

## Method

- **Decks:** identical recipe shape for every faction to isolate faction effects — 3 copies of each of the faction's 10 collectible cards (30) + a fixed 10-card Neutral package (`NEU_001`×2, `NEU_002`×2, `NEU_003`×2, `NEU_004`, `NEU_005`, `NEU_006`, `NEU_007`). All five decklists pass `DeckValidator`.
- **Bot:** deterministic greedy 1-ply search. Every candidate action (play with target variants, manual Evolution, attacks) is executed on a `GameState.DeepClone()` through the real `TurnPhaseMachine`, and the resulting position is scored (Leader HP, board value incl. keywords, hand size, Mana/EP/Soul differentials, lethal-on-board check). The bot never implements rules itself. Mulligan: replace cards costing 5+.
- **Caveats:** a 1-ply bot undervalues delayed Relics and multi-turn setups, overvalues immediate Leader damage, and evolves as soon as Evolution unlocks. "Win % when played" is confounded by faction strength and by game state (finishers are played in games already being won). Treat card-level numbers as flags, faction-level numbers as the signal. No draws and no action-cap hits occurred in 5,000 matches.

## Headline: P1 vs P2 is balanced

| Metric | Seed 20261224 (2,500) | Seed 777001 (2,500) | Combined (5,000) |
| :--- | :---: | :---: | :---: |
| **First player (P1) win rate** | **50.0%** (1,250–1,250) | 49.4% | **49.7%** |
| Avg game length | 13.3 player-turns | 13.3 | 13.3 |
| Avg winner's turn number | 7.4 | 7.4 | 7.4 |
| Avg winner Leader HP remaining | 10.0 | — | — |
| Avg manual Evolutions, P1 (2 EP) | 1.9 | — | — |
| Avg manual Evolutions, P2 (3 EP) | 2.6 | — | — |
| Avg first manual Evolution turn | P1: 5.0 · P2: 4.0 | — | — |

The Sprint 1 concern — P2's extra card + Turn 4 unlock + third EP being double compensation — does **not** show up under this bot: P1's first attack and 5-Mana answer turn offset it almost exactly. **No change to EP pools or unlock turns is recommended.** (Human play may differ; the bot evolves at the first legal opportunity in essentially every match, which is the line that most favors P2.)

Games are decisive: the winner ends at ~10 HP on their Turn 7–8, so the Evolution window (Turns 4–6) is where matches are decided, as designed.

## Faction balance: Astral dominant, Umbral weak

Non-mirror win rate (800 matches per faction per seed):

| Faction | Seed 20261224 | Seed 777001 | Combined | Verdict |
| :--- | :---: | :---: | :---: | :--- |
| **Astral** | 70.5% | 66.9% | **68.7%** | Overpowered |
| Pyroclast | 56.5% | 59.4% | 58.0% | Strong |
| Sylvan | 51.8% | 52.3% | 52.0% | Balanced |
| Solara | 40.9% | 40.6% | 40.8% | Weak |
| **Umbral** | 30.4% | 30.9% | **30.6%** | Underpowered |

### 5×5 matrix (row faction win %, seed 20261224, 100 matches/cell)

Diagonal cells are mirror matches and show the **first player's** win rate.

| Row \ Col | Solara | Umbral | Sylvan | Pyroclast | Astral |
| :--- | :---: | :---: | :---: | :---: | :---: |
| **Solara** | 43 | 53 | 55 | 30 | 30 |
| **Umbral** | 41 | 66 | 34 | 33 | 14 |
| **Sylvan** | 52 | 72 | 44 | 50 | 47 |
| **Pyroclast** | 72 | 67 | 58 | 45 | 32 |
| **Astral** | 76 | 87 | 60 | 64 | 55 |

Astral beats every faction, including a 87/13 rout of Umbral. Umbral loses to everyone. The spread replicates across seeds, so this is a real card-pool effect under this bot, not noise (per-cell n=100 gives ±~10pt noise; faction totals at n=800 give ±~3.5pt).

**Why Astral wins:** card draw plus bounce tempo. `AST_006` Chrono Warden (4-Mana 3/4 Ward, bounce on play, bounce + draw on Evolve) was played 1,536 times across 696 Astral matches — bounce-and-replay loops — at a 74% win rate when played. `AST_009` Time Spiral sits at 77–78%. Astral has four draw effects in its 10 cards; in a 40-card deck with 7-turn games, that velocity compounds.
**Why Umbral loses:** its costs are immediate (self-damage, Soul spending) and its payoffs are delayed or conditional, and the engine auto-spends Soulcraft whenever the Souls are available — the bot (and currently a human) cannot decline `SpendSoul`. `UMB_003` Grave Lantern (29–30% win when played, the lowest in the set) and `UMB_004` Ossuary Revenant (35%) are the biggest drags.
**Why Solara loses:** token boards run into the set's four AoE spells, team buffs need a board that survives, and its Relic is nearly unplayable under the bot (`SOL_008` Banner of First Light: 17–18% win when played).

## Watch-list outliers

| Card | Played in | Win % when played | Evolutions | Win % when Evolved | Assessment |
| :--- | :---: | :---: | :---: | :---: | :--- |
| `SYL_006` Thornweaver Adept | 589–604 Sylvan matches | 59–61% | 616–626 | 64–65% | Strong, as flagged in Sprint 1, but Sylvan overall is 52%. **No change now**; first lever if Sylvan rises is EvoHealth 6→5. |
| `AST_005` Clockwork Foundry | 75–83 Astral matches | 45% | — | — | **Not an outlier in practice.** The bot rarely plays it (delayed value), and Astral wins without it. The Sprint 1 concern was theoretical; human playtesting should confirm, but no nerf is justified by this data. |
| `NEU_007` Ascension Rite | 949–1,005 matches (all factions) | 49–52% | 933 free Evolutions / 2,500 matches | — | **Healthy.** Played in ~38% of matches, win rate at parity. The pre-unlock Evolution line is not breaking the P1/P2 balance. |
| `PYR_010` Ignivar Apex Dragon | 142–154 Pyroclast matches | 73–79% | 5–7 | 60–71% | High win % is mostly selection bias: an 8-Mana Haste finisher is played in games already being won, in only ~15% of Pyroclast matches. **No change**; monitor if Pyroclast's overall rate climbs after Astral/Umbral tuning. |

## Minimal CSV tuning proposals (not applied)

Six single-field changes, aimed at the two tails. Apply together, then re-run the same command and compare faction totals before tuning further.

| Card | Change | Rationale |
| :--- | :--- | :--- |
| `AST_006` Chrono Warden | `EvoEffectScript`: remove `;Draw(1)` | Bounce on play *and* Evolve is already the best tempo line in the set; the draw is what makes it loop. |
| `AST_009` Time Spiral | `BaseEffectScript`: remove `;GainMana(2)` | Bounce + draw 2 + EP is a full turn of value at 7 Mana; the Mana refund makes it free tempo. |
| `UMB_003` Grave Lantern | `BaseHealth` 2→3 (Countdown 3; update `BaseCardText`) | Worst card in the set. One extra Soul tick + delayed draw. |
| `UMB_004` Ossuary Revenant | `BaseHealth` 3→4, `EvoHealth` 5→6 | Sticky deathrattle body that currently trades down to everything. |
| `SOL_003` Aegis Initiate | `BaseAttack` 0→1, `EvoAttack` 2→3 | A 0-Attack Ward wall is a dead card vs. bounce/AoE; 1 Attack lets it contest 1-drops. |
| `SOL_008` Banner of First Light | `BaseHealth` 4→5 (Countdown 5; update `BaseCardText`) | 6 Mana for a delayed token stream needs the extra tick to ever pay off. |

Explicitly **not** proposed: EP/unlock changes (P1/P2 is at parity), `SYL_006`/`PYR_010` nerfs (see watch list), and any Core rules changes. One engine behavior worth a design decision (not a balance change): `SpendSoul` auto-spends when affordable, so Soulcraft is never optional — if the design intent is a choice, that is a Core/UX question for Antigravity, and Umbral's numbers should be re-measured after it is settled.

## Next steps

1. Apply the six CSV changes above; re-run both seeds; target every faction inside 45–55%.
2. Add a second bot policy (e.g. lower Leader-damage weight, Relic-aware valuation) as a sensitivity check before any larger tuning — Umbral and Solara are the factions most likely to be underrated by this bot.
3. Human playtest `AST_005` and the Soulcraft-choice question, which this bot cannot evaluate.

---

## Addendum: tuning applied — before/after (2,500 matches, same matrix)

The six proposals above were applied to `Docs/CARD_DATABASE.csv` (exactly six
rows changed; schema audit clean, 65 rows, RFC 4180 quoting preserved; zero
engine rule changes) and the identical run was repeated:
`dotnet run --project Tools/BalanceSim -- balance --matches-per-cell 100 --seed 20261224`,
plus the `777001` replication. Before/after below combines both seeds
(5,000 matches each side; per-seed P1 was 50.0%/49.4% before, 51.6%/48.4% after).

| Metric | Before | After | Change |
| :--- | :---: | :---: | :---: |
| **P1 (first player) win rate** | 49.7% | **50.0%** | +0.3 — inside the 47–53% target band |
| Astral | 68.7% | 63.4% | −5.4 |
| Pyroclast | 58.0% | 55.8% | −2.2 |
| Sylvan | 52.0% | 51.2% | −0.8 |
| Solara | 40.8% | 48.8% | **+8.0** |
| Umbral | 30.6% | 31.0% | +0.3 |
| Faction spread (max − min) | 38.1 pts | 32.4 pts | −5.7 |
| Avg game length | 13.3 player-turns | 13.3 player-turns | — |

### Reading the result

- **P1/P2 held.** 51.6% on the primary seed, 50.0% combined — comfortably
  inside the 47–53% band. The tuning did not disturb turn-order balance.
- **Solara is fixed** (40.8% → 48.8%). `SOL_003` Aegis Initiate at 1 Attack
  (37.7% → 48.4% win when played, primary seed) did most of the work;
  `SOL_008` Banner improved but remains weak (18.1% → 25.0%).
- **Astral came down but is still the outlier** (63.4%). `AST_006` remains at
  69.1% win when played and `AST_009` at 72.8%; the next Astral lever, if
  needed, is `AST_006` ManaCost 4→5 rather than further effect trimming.
- **Umbral did not move** (30.6% → 31.0%, within noise). The two buffs were
  too small to matter: `UMB_003` Grave Lantern is still the worst card in the
  set (29.3% win when played) because an extra Soul tick has little value
  while Soulcraft auto-spends, and `UMB_004`'s extra Health only nudged it
  (34.7% → 36.7%). Umbral needs a structural answer, not stat points:
  settle the Soulcraft-choice question in Core/UX first, then re-measure
  before buffing further. If a CSV-only lever is required before that,
  candidates are `UMB_002` Crimson Thrall losing its self-damage and
  `UMB_005` Soul Rend's Soulcraft cost 3→2 — proposed here, not applied.
- Sylvan and Pyroclast stayed in or near the healthy band with no direct
  changes, as expected.
