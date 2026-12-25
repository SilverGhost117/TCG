# Aethercrown: Ascension — Card Frame, Evolved State & HUD Spec

> **Status:** v1.0 concept spec for Unity implementation (Antigravity).
> **Companions:** [`Docs/GDD_MASTER.md`](GDD_MASTER.md) (rules) ·
> [`Docs/ART_VERTICAL_SLICE_SPEC.md`](ART_VERTICAL_SLICE_SPEC.md) (card art
> palettes, 3:4 masters, playmat) · [`Docs/CARD_DATABASE.csv`](CARD_DATABASE.csv)
> **Reference resolution:** 1920×1080. All px values are at that resolution;
> scale uniformly, never stretch. Card master ratio is 3:4.

## 0. Design principles

1. **Faction in under 0.5 s = triple encoding.** Every faction differs in
   **silhouette** (frame outline), **color** (palette from the art spec), and
   **badge** (crest glyph). Any one channel alone — grayscale, colorblind
   vision, 60 px thumbnail, peripheral glance — still identifies the faction.
   Color is never the only signal.
2. **One universal "Evolved" language.** Evolution always adds the same
   white-gold Aether treatment on top of the faction frame, so "has this
   evolved?" reads instantly across all factions.
3. **Board ≠ hand.** On the 5-slot battlefield a unit shows portrait, stats,
   and keyword icons only. Full rules text lives in hand and in the
   hover/inspect panel. This is what keeps 10 board units uncluttered.
4. **Numbers never move.** Mana, Attack, Health, EP, and counts sit in fixed
   positions on every card and every HUD state. Players scan positions,
   not layouts.

---

## 1. Faction frame silhouettes & badges

Crest/badge placement is identical for all factions: **top-center,
overlapping the frame edge**, ~18% of card width. Mana gem is always
top-left (same shape for all factions — a faceted circle — tinted per
faction), rarity gem always bottom-center, type ribbon always under the
name. Only silhouette, palette, crest glyph, and border texture change.

| Faction | Silhouette (outline) | Palette | Crest badge | Border texture |
| :--- | :--- | :--- | :--- | :--- |
| **Solara** | Symmetrical **cathedral arch** top edge; rounded upper corners, squared base | Burnished gold, warm ivory, sky azure | **Sun disc** with 8 short rays | Double gold filigree line, sunburst corners |
| **Umbral** | **Gothic pointed arch**; upper corners spike inward like thorns; one hairline crack down a side edge | Obsidian violet, spectral teal, blood crimson | **Crescent moon** cradling a teardrop soul-flame | Wrought-iron thorn vine, asymmetric |
| **Sylvan** | **Organic leaf outline**; no straight corners — all four corners are leaf tips, edges gently wavy | Lush emerald, warm amber, moss gold | **Sprout spiral** (fiddlehead fern) inside a leaf | Living vine with small leaves at corners |
| **Pyroclast** | **Fractured basalt**; jagged angular shards, bottom edge heavier/thicker than top | Molten crimson, volcanic orange, ash black | **Magma diamond** (flame cut into a cracked hexagon) | Cracked stone with glowing magma seams |
| **Astral** | **Chamfered rectangle** (45° cut corners) with two thin concentric ring arcs breaking the top edge | Deep sapphire, astral silver, violet starlight | **Orbiting rings** around a 4-point star | Astrolabe tick marks along edges, star rivets |
| **Neutral** | Plain **stone tablet**; simple rounded rectangle, **no crest protrusion** (badge sits flush) | Slate, bronze, parchment cream | **Spire shard** in a plain circle | Single bronze line, deliberately plain |

Silhouette test: at 60 px wide in pure black, the six outlines must be
distinguishable — arch vs. point vs. leaf vs. jagged vs. chamfer vs. plain.
If a frame fails that test, simplify the outline before adding detail.

### Sub-faction marks

Under the card name, a row of **one small glyph** (12 px at hand size,
hidden on board) marks the sub-faction. Same glyph family per faction,
three variants — e.g. Solara: sword (Dawnblade) / shield (Aegis) / lyre
(Radiant); Umbral: skull (Ossuary) / chalice (Crimson) / lantern (Grim
Harvest); Sylvan: wing (Fae) / antler (Groveborn) / thorn (Thornweaver);
Pyroclast: wing-claw (Cinderwing) / anvil (Emberforge) / obsidian shard
(Obsidian); Astral: quill-star (Starweaver) / gear (Clockwork) / hourglass
(Chrono). Neutral shows no glyph. Sub-faction is a collection/deckbuilding
signal, never a combat signal, so it stays small.

### Card anatomy (hand / inspect size, 3:4)

```
┌─────────────── crest ───────────────┐
│ (mana)   CARD NAME            (sub) │  top 12%: name bar on dark scrim
│                                     │
│              ART                    │  middle 52%: art, faction frame
│                                     │
├─────────────────────────────────────┤
│ Type — Sub-Faction        [rarity]  │  type ribbon
│ Rules text on scrim (see §4)        │  bottom 30%: text box
│ [ATK]                         [HP]  │  stat badges overlap bottom corners
└─────────────────────────────────────┘
```

- **Mana gem:** top-left, 44 px at 300 px card width, white numeral,
  faction-tinted gem. Cost reductions tint the numeral green; increases red.
- **Attack badge:** bottom-left, sword-blade shape, dark steel with white
  numeral. **Health badge:** bottom-right, shield/drop shape. Buffed stats
  show green numerals, damaged Health red, base stats white.
- **Relics** replace Attack/Health with a single centered **Countdown
  hourglass badge** at bottom-center; Spells show no stat badges.
- **Keyword icons** (board + hand): Ward = shield outline over portrait
  edge, Barrier = bubble ring, Bane = green droplet, Drain = red droplet
  with upward arrow, Haste = double chevron, Rush = single chevron,
  Stealth = eye with slash + 70% portrait opacity. Icons sit in a row
  above the stat badges; max 3 shown, "+n" overflow into inspect panel.

---

## 2. Evolved card state

Evolution is a **frame escalation**, not a new frame. Three layers, in
order of glanceability:

1. **Crown notch (silhouette).** The faction crest grows a white-gold
   **crown arc** behind it — three points rising above the top edge. This
   changes the outline, so Evolved reads in silhouette/peripheral vision
   before color registers. Same crown shape for every faction.
2. **Aether rim (color).** A 3 px white-gold inner rim inside the faction
   border, plus the art swaps to the `_evo` variant (per art spec).
   Faction palette stays dominant; gold is an accent, never a repaint.
3. **Stat badges escalate.** Attack/Health badges grow ~15%, gain a gold
   edge and a small upward chevron under the numeral. Numerals show the
   current (Evo) values; inspect panel shows base → Evo delta.

### Board aura (5-slot battlefield)

- Aura is **slot-local**: an elliptical glow on the playmat under the card,
  clipped to the slot footprint (never bleeding into neighboring slots),
  faction-tinted core with a white-gold edge. Slow 2.4 s breathing pulse
  between 35–55% opacity; static at 45% under reduced-motion settings.
- No particle systems per unit. One shared soft-glow sprite, tinted per
  faction, is the entire effect — 10 evolved units cost 10 sprites.
- Board unit rendering (both states): portrait crop, mana gem (small),
  Attack/Health badges, keyword icon row, crest mini-badge top-center.
  Evolved adds crown notch + gold rim + aura. Exhausted (attacked /
  summoning sick) units desaturate to 60% and dim; ready units keep full
  saturation — readiness must read faster than faction.
- **Targeting states override decoration:** legal targets get a bright
  white outline pulse; Ward units get a shield dome outline while an
  attack is being declared; illegal targets dim to 40%. These states
  suppress the aura pulse so signals never compete.

---

## 3. HUD layout — 1920×1080

Safe margin 24 px. Board lanes centered; all persistent numbers in fixed
clusters at screen edges; center of screen belongs to the battlefield.

```
┌──────────────────────────────────────────────────────────────────┐
│ [Enemy Hero  ♥20]   enemy hand (card backs)      [E-Mana 4/6]    │  y 24–150
│ [E-EP ●●○]                                       [Deck 31][GY 9] │  right rail
│                                                                  │
│        [slot][slot][slot][slot][slot]   ← enemy board y ~250     │
│   ─────────────── battle line ───────────────      [End Turn]    │  y ~520
│        [slot][slot][slot][slot][slot]   ← player board y ~600    │
│                                                                  │
│ [Hero ♥20] [EP ●●] [Mana ◆◆◆◇◇ 3/5]   hand fan    [Deck][GY]    │  y 880–1056
│ [Soul 🔥 4]                                  [Soul][timer]       │
└──────────────────────────────────────────────────────────────────┘
```

### Element spec

| Element | Position (1920×1080) | Spec |
| :--- | :--- | :--- |
| Enemy hero portrait + HP | top-left, 120×120, HP badge bottom-right of portrait | HP numeral ≥28 px; HP ≤5 pulses red edge |
| Enemy hand | top-center, card backs fanned, count badge | backs only; count always visible |
| Enemy Mana | top-right cluster | `current/max` numeral + mini gem row (filled/empty) |
| Enemy EP orbs | under enemy hero | orbs = max EP (2 or 3 by seat), filled = available; **locked state** before unlock turn shows hollow orbs with a small lock + "T5"/"T4" label |
| Board slots | two rows of 5, slot 168×224 (3:4), 16 px gaps, centered | enemy row y≈250, player row y≈600; slot markers recessed per playmat spec |
| End Turn button | right-center, 180×64 | label swaps to "Enemy Turn" (disabled, dimmed) + turn timer ring |
| Player hero + HP | bottom-left, 140×140 | mirror of enemy hero, slightly larger (it's yours) |
| Player EP orbs | right of player hero, 36 px orbs | same locked/filled language as enemy; spending animates one orb draining |
| Player Mana | bottom cluster right of EP | gem row up to 10 (filled = current, hollow = spent, ghost = future max) + `current/max` numeral ≥24 px |
| Deck / Graveyard / Soul | right rail, two stacks (enemy top, player bottom) | deck = card-back stack + count; graveyard = tombstone icon + count, click to inspect; **Soul count** = teal flame icon + numeral, shown for both players (Soulcraft is public information), pulses when a SpendSoul gate in hand becomes affordable |
| Player hand | bottom-center fan, cards 190×253, overlap scales 3→9 cards | hover raises card to 300×400 inspect size; playable cards get soft white top-edge glow; unplayable dimmed 55% |
| Inspect panel | left-center overlay on hover/right-click | full card at 360×480 + keyword glossary lines; never covers board center |

### EP orb rules (from GDD §4.1)

- P1 (going first): 2 orbs, locked until Turn 5. P2: 3 orbs, locked until
  Turn 4. Locked orbs render hollow with the unlock turn labeled — the
  compensation asymmetry should be *visible*, not discovered.
- Max 1 manual Evolution per turn: after evolving, remaining orbs show a
  diagonal "spent this turn" slash until next turn, distinct from empty.
- Free auto-Evolution (e.g. Ascension Rite) never touches the orbs; the
  crown-notch animation plays with a "FREE" ribbon flash instead.

### Clutter budget

Persistent on-screen elements: 2 heroes, 2 mana clusters, 2 EP clusters,
2 deck/GY/Soul stacks, 10 slots, hand, End Turn. Everything else
(graveyard contents, keyword definitions, history log, settings) is
on-demand overlay. No floating combat text except damage/heal numerals
on the affected badge, fading in 0.8 s.

---

## 4. Card-face text scrim & typography

- **Scrim:** bottom 32% of the card face carries a vertical gradient,
  rgba(10,10,14,0.88) at the bottom edge → transparent at the top of the
  text zone, plus a 1 px faction-tinted hairline where scrim meets art.
  Name bar uses the same scrim flipped (dark at top). Art direction
  already keeps the bottom 25% dark (art spec) — scrim guarantees
  legibility even when art doesn't cooperate.
- **Text:** name ≥20 px at 300 px card width, rules ≥15 px, line-height
  1.25, off-white (#F5EFE2) on scrim (contrast ≥7:1). Keywords bolded in
  faction accent color with their icon inline on first mention.
  Numbers in rules text (damage, Souls, Countdown) bold white.
- **Localization:** text box sized for +40% string expansion (German/
  Spanish); rules text auto-shrinks to a 12.5 px floor before truncating,
  and truncation never hides a keyword or number — it hides flavor text
  first. Flavor text is inspect-panel only, never on the board.
- **Accessibility:** faction ID never color-only (§1); stat numerals have
  dark outline stroke; reduced-motion setting disables aura pulse, crown
  animation, and card fan sway; colorblind palettes are unnecessary
  because silhouette + badge carry identity, but HP/damage red-green
  numerals also differ by position and icon.

## 5. Implementation notes for Unity

- One frame prefab per faction (silhouette mesh/sprite + crest + border),
  one shared Evolved overlay (crown arc + gold rim + badge set), one
  shared aura sprite tinted per faction. Card data drives tint/glyph
  selection from `Faction`/`SubFaction` enums — no per-card UI code.
- Frame art at 512×683 (half master) is sufficient for hand size; inspect
  panel reuses the same sprite scaled — do not ship 1024-wide frames.
- All HUD numbers bind to `PlayerState` fields (`LeaderHealth`,
  `CurrentMana/MaxMana`, `CurrentEP`, deck/graveyard counts, `SoulCount`);
  presentation reads state, never computes rules (STUDIO_RULES).
