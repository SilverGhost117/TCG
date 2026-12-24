# Aethercrown: Ascension — Pack Economy

> **Status:** Baseline v1.0 for Sprint 2. Rates below are the approved baseline;
> Monte Carlo results and recommended tweaks are measured, not asserted
> (`Tools/BalanceSim` pack-montecarlo mode, 10,000 players per cohort).
> **Pool:** 58 collectible cards from `Docs/CARD_DATABASE.csv`
> (21 Common, 16 Rare, 16 Epic, 5 Legendary). Tokens are never in packs.
> Decks remain `DeckValidator` compliant: exactly 40 cards, 1 Main Faction +
> Neutral, max 3 copies per `CardId`.

## 1. Pack composition (baseline)

5 cards per pack. Within a rarity, every collectible card of that rarity is
equally likely. There is **no duplicate protection** in the baseline: a pack
can contain a 4th+ copy, which is disenchanted (see §3).

| Slot | Common | Rare | Epic | Legendary |
| :--- | :---: | :---: | :---: | :---: |
| Slots 1–4 (each) | 70% | 22% | 6% | 2% |
| Slot 5 (guaranteed Rare+) | — | 76% | 18% | 6% |

Expected yield per pack: **2.80 Common, 1.64 Rare, 0.42 Epic, 0.14 Legendary**
(before pity). Gross disenchant value if every card were dusted: ~145 Dust/pack.

### Pity timers

- **Epic pity: 10 packs.** If 9 consecutive packs contain no Epic, the 10th
  pack's Slot 5 is upgraded to Epic.
- **Legendary pity: 30 packs.** If 29 consecutive packs contain no Legendary,
  the 30th pack's Slot 5 is upgraded to Legendary.
- If both would trigger on the same pack, Legendary takes precedence and the
  Epic counter keeps its value. A natural Epic or Legendary resets the Epic
  counter; a natural Legendary resets the Legendary counter.
- Pity counters are **account-level and shared across every purchase channel**
  (Gold, bundles, Steam DLC — see §6). They persist across sessions and are
  shown to the player on request (odds/pity disclosure).

## 2. What the baseline actually costs a player (Monte Carlo)

Simulation: `dotnet run --project Tools/BalanceSim -- pack-montecarlo --players 10000 --seed 20261224`.
Two player models, 10,000 players each:

- **Focused:** targeting one faction deck; immediately disenchants other
  factions' cards and copies beyond 3; crafts missing deck copies
  cheapest-first whenever Dust allows.
- **Collector:** keeps up to 3 copies of everything; disenchants only extras;
  crafts missing playset copies cheapest-first.

"Reference starter decklist" is the exact 40-card list used in
`Docs/BALANCE_REPORT_SPRINT2.md` (3× each faction card incl. 3× Legendary,
plus the fixed Neutral package). "First legal deck" is any 40-card
`DeckValidator`-legal deck for the faction, however composed.

### Baseline results (mean / median / p90 packs)

| Goal | Focused | Collector |
| :--- | :---: | :---: |
| First legal 40-card faction deck | **19.9 / 20 / 24** | 32.0 / 32 / 38 |
| Reference starter decklist (optimized) | 54.8 / 55 / 70 | 100.6 / 99 / 137 |
| Full 3-copy playset collection (58 cards, 174 copies) | — | 137.3 / 136 / 161 |
| 3-copy playset of one specific Common | crafted early* | 14.5 / 15 / 19 |
| 3-copy playset of one specific Rare | crafted early* | 24.8 / 26 / 36 |
| 3-copy playset of one specific Epic | 20.6 / 20 / 27 | 52.4 / 54 / 63 |
| 3-copy playset of one specific Legendary | 54.0 / 55 / 70 | 91.5 / 94 / 137 |

\* Focused players craft cheap deck copies almost immediately, so those two
cells measure Dust income, not pack luck.

### Verdict vs. the 20–30 pack target

- **First legal deck: baseline is on target for a focused player (19.9 packs,
  p90 24)** and slightly over for a collector (32.0). No rate change is needed
  if "complete a faction deck" means a legal, playable deck.
- **Optimized reference decklist: baseline is well outside target (54.8 focused).**
  The binding constraint is 3 copies of the faction Legendary plus 9 Epics:
  crafting alone prices the list at 10,600 Dust if nothing were pulled.
  No plausible rarity-rate tweak closes that gap without flooding the economy;
  it is a product problem, not a rates problem (see §4).

## 3. Dust (disenchant / craft)

| Rarity | Disenchant | Craft | Ratio |
| :--- | :---: | :---: | :---: |
| Common | 5 | 40 | 1:8 |
| Rare | 20 | 100 | 1:5 |
| Epic | 100 | 400 | 1:4 |
| Legendary | 400 | 1,600 | 1:4 |

Rules: only copies beyond the 3-copy playset are auto-flagged as extras;
disenchanting a card you own ≤3 copies of requires explicit confirmation.
Crafting is always available for every collectible card (no rotation lockout
in the Starter Test Set). Dust is account-bound, never purchasable directly,
and never tradable.

## 4. Recommended tweaks (measured)

Variant run: `--variant tweaked` applies **duplicate protection** (a pack slot
cannot roll a card you already own 3 copies of, until every card of that
rarity is complete) plus **Epic craft 400→200, Legendary craft 1,600→800**.
Everything else identical, same seed, 10,000 players per cohort:

| Goal | Baseline (focused / collector) | Tweaked (focused / collector) |
| :--- | :---: | :---: |
| First legal faction deck | 19.9 / 32.0 | **16.9 / 25.5** |
| Reference starter decklist | 54.8 / 100.6 | **37.5 / 77.4** |
| Full playset collection | — / 137.3 | — / **97.9** |

Recommendations, in order:

1. **Adopt duplicate protection.** It is the single highest-trust change:
   collector first-deck drops into the 20–30 window (25.5), full collection
   drops by ~40 packs, and no player ever opens a dead 4th Legendary.
2. **Halve Epic/Legendary craft costs (200 / 800)** if the reference decklist
   is meant to be a realistic mid-term goal: 54.8 → 37.5 packs focused.
   Even then it stays above 30 — accept that, or use a product lever:
3. **Product lever instead of rate inflation:** a one-time faction Starter
   Deck bundle (the reference list, account-bound) or faction-targeted packs.
   This puts an optimized deck at a known price without devaluing packs for
   everyone else. Do not chase 20–30 packs for the optimized list by raising
   Legendary rates; at 5 Legendaries in the pool that mostly prints Dust.

If none of the tweaks are adopted, the baseline is still shippable: focused
players field a legal deck at ~20 packs and the full collection completes at
~137 packs, which is a sane long-tail for a 58-card set.

## 5. Gold and quest pacing (~100 Gold per pack)

Design target: an active free player earns roughly **one pack per day**,
so a first legal deck lands in ~3 weeks focused (faster with the tweaks),
and the reference list is a ~2-month goal or a bundle purchase.

| Source | Gold | Notes |
| :--- | ---: | :--- |
| Daily quest (1/day, 1 reroll) | 60 | Play/win with a faction, cast spells, Evolve units — never "open packs" |
| First win of the day | 20 | |
| Win reward | 10, cap 30/day | Prevents bot-farming from outpacing quests |
| Weekly quest | 250 | ~3.5 packs/week on top of dailies |
| Ranked/season rewards | packs + Dust | Cosmetics and packs only, no exclusive cards |

Steady state: ~110 Gold/day from dailies + ~36/day amortized weekly ≈
**1.4 packs/day** for a daily-active player, ~0.7/day for a
three-days-a-week player. New-player onboarding should front-load ~10 packs
(tutorial + first-week quests) so the first legal deck is reachable inside
the first week for focused players; the Monte Carlo numbers above assume
packs only, with no onboarding grant.

Gold is earned-only. If Gold is ever sold, it must price packs at the same
effective rate as bundles (§6) — no channel may be the "cheap" way to packs.

## 6. Steamworks bundle parity rules

1. **Same goods, same price.** Every Steam DLC bundle (e.g. 10/25/50 packs,
   Starter Deck) must have an in-game equivalent at the same effective
   price per pack. No Steam-exclusive cards, rates, pity, or Dust.
2. **One account, one pity.** Pity counters, Dust, and collection live on the
   game account, not on Steam. Buying through Steam vs. in-game is invisible
   to the economy; counters never reset or fork by channel.
3. **Cards are account-bound, not Steam items.** Do not issue cards as Steam
   Inventory items: no trading, no Community Market, no gifting of packs or
   Dust. This keeps the economy closed and avoids market/gambling exposure.
4. **Regional pricing via Steam's matrix**, reviewed per bundle; the parity
   rule in (1) applies within each region, not across regions.
5. **Odds disclosure everywhere packs are sold:** slot rates (§1), pity
   thresholds, and the duplicate-protection rule (if adopted) shown in-game
   and on the Steam store page, satisfying regional loot-box disclosure laws.
6. **Refunds and chargebacks revoke unopened packs** from the bundle first,
   then Dust/cards gained from opened packs of that bundle, in that order;
   accounts never go negative on collection size below what they owned
   pre-purchase.
7. **Purchase caps:** one-time bundles (Starter Deck, welcome bundle) are
   once per account, enforced server-side, identically on Steam and in-game.
8. **No direct Dust or Gold sales at a discount to pack value.** If currency
   is sold, 100 Gold must cost the same as one pack in the cheapest bundle,
   so bundles compete on convenience, not on a hidden exchange-rate edge.

## 7. Open decisions

- Adopt duplicate protection + cheaper Epic/Legendary crafting (§4), or ship baseline?
- Is the 20–30 pack target for a *legal* deck (baseline already meets it for
  focused players) or the *optimized* list (needs the Starter Deck product)?
- Onboarding pack grant size (recommend ~10) — re-run the Monte Carlo with a
  starting grant before locking quest Gold values.
