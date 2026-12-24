# AETHERCROWN: ASCENSION — Vertical Slice Audio Spec & Cue Sheet

> **Status:** v1.0 — Vertical Slice Audio Specification  
> **Companion Documents:** [`Docs/GDD_MASTER.md`](GDD_MASTER.md) · [`Docs/ART_VERTICAL_SLICE_SPEC.md`](ART_VERTICAL_SLICE_SPEC.md)  
> **Unity Asset Root:** `Assets/_Project/Audio/` (`BGM/`, `SFX/`, `Stingers/`)

---

## 1. Technical & Mixing Standards

| Category | Master Format | Unity Import Compression | Loudness / Peak Target | Loop / Tail Rule |
| :--- | :--- | :--- | :--- | :--- |
| **Music Loops (`BGM_*`)** | 48 kHz / 24-bit Stereo WAV | Streaming · Vorbis (Quality `70`) | `-16 LUFS` integrated (`-1.5 dBTP` max) | Seamless beat-locked loop; render reverb tail baked into Bar 1 |
| **UI & Card SFX (`SFX_*`)** | 48 kHz / 24-bit Mono/Stereo WAV | Decompress on Load (PCM for `<1s`; ADPCM for `1–3s`) | `-10` to `-6 dBFS` peak (tiered by combat weight) | Zero leading silence (`<5 ms` attack); natural fade-out tail |
| **Stingers & Fanfares (`STG_*`)** | 48 kHz / 24-bit Stereo WAV | Compressed in Memory · Vorbis (`85`) | `-12 LUFS` / `-1.0 dBTP` | Triggered with temporary `-6 dB` ducking on `BGM` mixer bus |

### Unity AudioMixer Bus Architecture
- `Master` → `BGM` (duckable during Evolution, Victory/Defeat, and Legendary Pack Reveal) · `SFX_UI` · `SFX_Combat` · `SFX_Fanfare`
- **Pitch Randomization:** Apply subtle `±4%` random pitch variation (`0.96–1.04`) on high-frequency SFX (`SFX_Card_Draw`, `SFX_Card_Hover`, `SFX_Combat_Hit`) to prevent listener fatigue during rapid play.

### AI-Audio Provenance Tag Format (Steam / Google Play Disclosure)
Record per imported asset in `Assets/_Project/Audio/AUDIO_PROVENANCE.csv`:
```text
<CueId> | GEN: PreGen-AI-Audio / DAW-Layered | MODEL: <Tool+Version> | HUMAN_EDIT: Trim/Loop/EQ/Master | LICENSE: Commercial-Studio-Owned
```

---

## 2. Music Loops (`Assets/_Project/Audio/BGM/`)

| Cue ID | Asset Path | Duration | Mood & Role | Generation Prompt |
| :--- | :--- | :---: | :--- | :--- |
| **`BGM_MainMenu_Loop`** | `Audio/BGM/BGM_MainMenu_Loop.wav` | `90–120s` (seamless loop, `84 BPM`, D Dorian) | Noble, wondrous, high-fantasy anticipation; calm enough for deckbuilding and pack browsing | *"High-fantasy orchestral game main menu music loop, sweeping solo cello and warm string ensemble over gentle harp arpeggios, shimmering celesta starlight accents, subtle noble French horn melody, grand mystical citadel atmosphere, inspired by classic JRPG and fantasy card game themes, warm cinematic acoustic mix, seamless loop, 84 BPM, no vocals, no heavy percussion"* |
| **`BGM_Match_Loop`** | `Audio/BGM/BGM_Match_Loop.wav` | `120–150s` (seamless loop, `118 BPM`, D Minor) | Tense, driving, heroic tactical duel; rhythmic momentum without drowning out SFX | *"High-fantasy tactical card battle background music loop, driving staccato strings, crisp orchestral war drums and frame percussion, heroic brass counter-melodies, sparkling harpsichord and arcane chimes, energetic strategic tension suitable for a competitive digital TCG match, clean midrange leaving room for UI sound effects, seamless loop, 118 BPM, no vocals"* |

---

## 3. Card, UI & Combat SFX (`Assets/_Project/Audio/SFX/`)

| Cue ID | Asset Path | Duration | Mood & Tactile Feel | Generation Prompt |
| :--- | :--- | :---: | :--- | :--- |
| **`SFX_Card_Draw`** | `Audio/SFX/SFX_Card_Draw.wav` | `0.25s` | Crisp, tactile, parchment-meets-silk slide | *"Crisp short trading card draw sound effect, heavy linen-textured parchment card sliding cleanly off a wooden deck with a tiny airy paper flick at the end, close-miked studio foley, dry clean tail, no music, no reverb wash"* |
| **`SFX_Card_Hover`** | `Audio/SFX/SFX_Card_Hover.wav` | `0.10s` | Feather-light, subtle, non-fatiguing tactile tick | *"Ultra-short subtle fantasy UI hover tick sound effect, soft velvet brush combined with a whisper-quiet crystalline glass chime ping, gentle and unobtrusive for rapid card hand hovering, 100ms, dry clean mix"* |
| **`SFX_Play_Unit`** | `Audio/SFX/SFX_Play_Unit.wav` | `0.55s` | Grounded, weighty tabletop thud + heroic steel chime | *"Fantasy card game unit summon sound effect, solid heavy stone-and-wood tabletop card slam layered with a subtle metallic armor clink and warm low brass pulse, tactile and decisive impact, 0.55 seconds, clean tail"* |
| **`SFX_Play_Spell`** | `Audio/SFX/SFX_Play_Spell.wav` | `0.75s` | Luminous arcane whoosh + resonant harmonic sparkle | *"High-fantasy arcane spell cast sound effect, fast rising magical wind whoosh blooming into sparkling crystalline chimes and resonant harp harmonic shimmer, bright and mystical, 0.75 seconds, clean fade"* |
| **`SFX_Play_Relic`** | `Audio/SFX/SFX_Play_Relic.wav` | `0.80s` | Ancient, resonant, weighty stone-and-bronze placement | *"Fantasy relic artifact placement sound effect, heavy carved stone monolith locking onto an altar followed by a resonant antique bronze bell hum and faint humming arcane rune pulse, 0.8 seconds"* |
| **`SFX_Combat_Hit`** | `Audio/SFX/SFX_Combat_Hit.wav` | `0.40s` | Punchy, kinetic steel-and-impact clash (scale pitch/gain by Attack value) | *"Punchy fantasy RPG melee combat hit sound effect, sharp sword clash impact layered with a tight low-end kinetic thump and brief metallic ring, crisp transient for card-to-card attack collision, 0.4 seconds, dry punchy mix"* |
| **`SFX_Barrier_Shatter`** | `Audio/SFX/SFX_Barrier_Shatter.wav` | `0.65s` | Crystalline protective deflection breaking cleanly | *"Magical energy shield shatter sound effect, high crystalline glass dome deflecting a strike then fracturing into glittering sparkling shards with a brief resonant arcane hum drop, crisp high-frequency shimmer, 0.65 seconds"* |
| **`SFX_Bane_Trigger`** | `Audio/SFX/SFX_Bane_Trigger.wav` | `0.70s` | Venomous, wicked, unmistakable instant-kill sting | *"Dark fantasy lethal venom strike sound effect, sharp razor hiss and thorny bramble snap layered with an eerie descending dark-magic sting and subtle corrosive sizzle, menacing instant-death audio cue, 0.7 seconds"* |
| **`SFX_Evolution_Transform`** | `Audio/SFX/SFX_Evolution_Transform.wav` | `1.65s` | **Signature Hero Moment** — soaring golden Aether surge + thunderous power-up chord | *"Epic high-fantasy magical ascension evolution transformation sound effect, dramatic rising golden energy inhale with swirling orchestral harp glissando and sparkling arcane chimes peaking into a triumphant resonant crystalline boom, glowing angelic chord swell and shimmering ember tail, iconic TCG power-up moment, 1.65 seconds"* |

---

## 4. Match Stingers & Pack Reveal Fanfares (`Assets/_Project/Audio/Stingers/`)

| Cue ID | Asset Path | Duration | Mood & Emotional Payoff | Generation Prompt |
| :--- | :--- | :---: | :--- | :--- |
| **`STG_Victory`** | `Audio/Stingers/STG_Victory.wav` | `3.5s` | Triumphant, heroic, celebratory brass & choir-like orchestral cadence | *"Triumphant high-fantasy victory fanfare stinger, bright heroic brass horns, soaring strings, sparkling chimes, and crisp timpani roll resolving on a grand major chord with warm cathedral hall decay, 3.5 seconds, clean ending"* |
| **`STG_Defeat`** | `Audio/Stingers/STG_Defeat.wav` | `3.2s` | Solemn, dignified, melancholic minor resolution (never harsh or grating) | *"Solemn high-fantasy defeat musical stinger, descending low cellos and muted French horn over a distant muffled war drum hit resolving on a somber open minor chord with soft fading wind, dignified and atmospheric, 3.2 seconds"* |
| **`STG_Pack_Open`** | `Audio/Stingers/STG_Pack_Open.wav` | `1.8s` | Tactile wax/foil tear building into luminous anticipation burst | *"Fantasy digital card pack opening sound effect, crisp tactile wax seal crack and metallic foil wrapper tear swelling into a rising golden arcane whoosh and bright magical light burst revealing cards, exciting and rewarding, 1.8 seconds"* |
| **`STG_Reveal_Epic`** | `Audio/Stingers/STG_Reveal_Epic.wav` | `1.5s` | Shimmering violet-gold sparkle flourish; distinct step up from Common/Rare | *"Fantasy loot reveal fanfare for an Epic rarity card, shimmering ascending harp and celesta arpeggio paired with a glossy magical foil whoosh and bright crystalline bell chord, exciting and magical, 1.5 seconds"* |
| **`STG_Reveal_Legendary`** | `Audio/Stingers/STG_Reveal_Legendary.wav` | `3.2s` | Showstopping prismatic orchestral hit — brass, bells, angelic shimmer & bass drop | *"Grand showstopping Legendary rarity card reveal fanfare for a high-fantasy TCG, dramatic brief silence inhale into a thunderous orchestral timpani and sub-bass drop, blazing triumphant golden brass fanfare, cascading cathedral bells, sparkling prismatic starlight chimes, and soaring victorious high strings, unforgettable gacha/TCG jackpot payoff, 3.2 seconds"* |

---

## 5. `GameEvent` → Audio Cue Binding Map (For `Aethercrown.Unity`)

| Core `GameEvent` / UI Hook | Audio Cue ID | Notes |
| :--- | :--- | :--- |
| Main Menu / Deckbuilder Scene Load | `BGM_MainMenu_Loop` | Crossfade `1.0s` into `BGM_Match_Loop` on Match Start |
| `CardDrawnEvent` | `SFX_Card_Draw` | Stagger `0.12s` per card on multi-draw (`Draw(2)`) |
| `CardVisualController.OnPointerEnter` | `SFX_Card_Hover` | Cooldown `0.06s` to avoid rapid-sweep spam |
| `CardPlayedEvent` (`Unit` / `Spell` / `Relic`) | `SFX_Play_Unit` / `SFX_Play_Spell` / `SFX_Play_Relic` | Dispatched by `CardData.CardType` |
| `AttackDeclaredEvent` / `DamageDealtEvent` | `SFX_Combat_Hit` | Scale volume/pitch subtly for heavy hits (`>= 5` dmg) |
| `BarrierConsumedEvent` | `SFX_Barrier_Shatter` | Plays instead of flesh/steel hit when damage reduced to `0` |
| `BaneTriggeredEvent` | `SFX_Bane_Trigger` | Layer `0.08s` after `SFX_Combat_Hit` or effect damage |
| `UnitEvolvedEvent` | `SFX_Evolution_Transform` | Duck `BGM` by `-5 dB` for `1.2s` |
| `MatchEndedEvent` (Win / Loss) | `STG_Victory` / `STG_Defeat` | Fade `BGM_Match_Loop` out over `0.5s` |
| Pack Opening Flow (`PackOpened` / `Epic` / `Legendary`) | `STG_Pack_Open` / `STG_Reveal_Epic` / `STG_Reveal_Legendary` | Duck `BGM_MainMenu_Loop` by `-6 dB` during `STG_Reveal_Legendary` |
