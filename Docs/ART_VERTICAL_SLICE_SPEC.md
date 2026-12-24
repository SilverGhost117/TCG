# AETHERCROWN: ASCENSION — Vertical Slice Art Spec & Provenance Registry

> **Status:** v1.0 — Vertical Slice Batch 1  
> **Companion Documents:** [`Docs/GDD_MASTER.md`](GDD_MASTER.md) · [`Docs/CARD_DATABASE.csv`](CARD_DATABASE.csv) · [`Docs/AUDIO_SPEC.md`](AUDIO_SPEC.md)  
> **Card Master Standard:** `3:4` vertical (`1024 x 1365 px`, PNG sRGB, alpha off) · Upper-middle 60% subject focal framing · Top 15% low-clutter sky/background for Name/Mana · Bottom 25% darker/lower-contrast for rules box legibility  
> **Board Playmat Standard:** `16:9` (`1920 x 1080 px`, PNG sRGB) · Low-contrast dark slate center so card frames, Ward shields, and Epic/Legendary foil shaders pop cleanly  
> **Negative Prompt (Universal for All Cards):** `3D render, CGI plastic, photorealistic photography, flat vector clip art, chibi, blurry, muddy colors, cluttered unreadable silhouette, cropped head, extra limbs, distorted hands, text, logo, UI frame, card border, watermark, signature, low resolution`

---

## 1. AI-Generation Provenance Convention (Steam & Google Play Disclosure)

Every generated asset in `Assets/_Project/Art/` tracks a standardized provenance tag for storefront compliance (Steam *Pre-Generated AI Content Disclosure* and Google Play *AI-Generated Content Metadata*):

```text
PROV-ID: <AssetKey> | GEN: PreGen-AI-2D | MODEL: <Tool/Model+Version> | HUMAN_EDIT: Paint-Over/Crop/ColorGrade | LICENSE: Commercial-Studio-Owned | REVIEW: Pending
```

- **Important Gameplay Note on Spells & Relics:** Per `Docs/GDD_MASTER.md` Section 4.2 and `CardData.CanEvolve`, **Units** generate both `<CardId>.png` and `<CardId>_evo.png` for active match Evolution. **Spells and Relics** cannot evolve in-match (`EvolvedState = Empty`); their `_evo` / Showcase direction below is marked **`[Optional Showcase / Foil Variant]`** for future premium animated styles without creating unused gameplay assets.

---

## 2. Faction Card Art — Batch 1 (15 Priority Cards)

All card files map directly to `Assets/_Project/Art/Cards/<CardId>.png` (and `<CardId>_evo.png` for Units), matching `ArtAssetPath` in `Docs/CARD_DATABASE.csv`.

---

### Faction 1: Solara Dominion *(Burnished Gold, Warm Ivory, Sky Azure)*

#### `SOL_001` — Dawnblade Captain *(Unit · Rare · 3 Mana · 2/3 → 4/5 · Ward)*
- **Output Paths:** `Assets/_Project/Art/Cards/SOL_001.png` · `Assets/_Project/Art/Cards/SOL_001_evo.png`
- **Base Art Prompt:**
  > High-fantasy digital trading card game illustration, 2D painterly anime-fantasy style, armored sun paladin captain raising a gleaming golden broadsword and ivory kite shield on a sunlit white marble citadel bridge, sunburst filigree pauldrons, flowing azure-and-ivory cape, banners fluttering in background, burnished gold warm ivory and sky azure color scheme, dramatic golden-hour god-rays and luminous rim lighting, crisp heroic silhouette, intricate hand-painted brushwork, medium-shot 3:4 vertical portrait, clean sunlit sky in upper 15%, darker shadowed bridge stone in lower 25%, no text, no card frame, no borders
- **Evolved (`_evo`) Variant Art Direction:**
  > Low-angle Dutch-tilt charge pose as the Dawnblade Captain slams his shield forward while his broadsword erupts in radiant golden-white Aether fire; sunlit cathedral archways shatter into luminous halo rings behind him; stronger golden-white volumetric backlighting, wind-whipped cape, floating Aether embers and sunburst runes radiating outward (signaling his `OnEvolve: BuffAllAllies(+1/+1)` Valor Surge).
- **Provenance Tag:** `PROV-ID: SOL_001(+_evo) | GEN: PreGen-AI-2D | STYLE: GDD-Solara-v1 | HUMAN_EDIT: SafeZone-Crop+RimPass | DISCLOSURE: Steam/Play-PreGen`

#### `SOL_006` — Shieldwall Decree *(Spell · Rare · 4 Mana)*
- **Output Path:** `Assets/_Project/Art/Cards/SOL_006.png`
- **Base Art Prompt:**
  > High-fantasy digital trading card game spell illustration, 2D painterly anime-fantasy style, floating unrolled golden parchment decree scroll blazing with radiant solar runes high above a phalanx of ivory-and-gold knights locking towering sunburst shields together, translucent golden dome barrier expanding overhead, burnished gold warm ivory and sky azure palette, dramatic descending dawn god-rays and warm specular highlights, painterly brushwork, vertical 3:4 composition, open sunlit sky in upper 15%, deep shadowed shield bases in lower 25%, no text, no card frame
- **Evolved / `[Optional Showcase Variant]` Direction:**
  > *(Spell — not evolvable in match.)* For optional Rare-Foil Showcase variant: tighten camera onto the glowing wax-and-gold solar seal fracturing into blinding white-gold shockwaves over armored silhouettes, boosting high-contrast rim speculars for the `Rare` metallic sheen shader.
- **Provenance Tag:** `PROV-ID: SOL_006 | GEN: PreGen-AI-2D | STYLE: GDD-Solara-v1 | HUMAN_EDIT: SafeZone-Crop | DISCLOSURE: Steam/Play-PreGen`

#### `SOL_008` — Banner of First Light *(Relic · Epic · 6 Mana · Countdown 4)*
- **Output Path:** `Assets/_Project/Art/Cards/SOL_008.png`
- **Base Art Prompt:**
  > High-fantasy digital trading card game relic illustration, 2D painterly anime-fantasy style, towering gilded war banner embroidered with a radiant rising sun planted firmly into white marble citadel battlements at first dawn, translucent golden ribbons and sun-motes spiraling from the spearhead, distant cathedral spires in morning mist, burnished gold warm ivory and sky azure palette, intense dawn backlight and crisp rim lighting on silk folds, vertical 3:4 framing, clear golden-blue sky in upper 15%, shadowed stonework in lower 25%, no text, no card frame
- **Evolved / `[Optional Showcase Variant]` Direction:**
  > *(Relic — not evolvable in match.)* For optional Epic Showcase / final-countdown inspiration: banner silk blazing with white-gold Aether threads as spectral Dawn Knight silhouettes rally beneath it, heightened vertical light shafts to pair with `Epic` animated foil shimmer.
- **Provenance Tag:** `PROV-ID: SOL_008 | GEN: PreGen-AI-2D | STYLE: GDD-Solara-v1 | HUMAN_EDIT: SafeZone-Crop | DISCLOSURE: Steam/Play-PreGen`

---

### Faction 2: Umbral Covenant *(Obsidian Violet, Spectral Teal, Blood Crimson)*

#### `UMB_003` — Grave Lantern *(Relic · Common · 2 Mana · Countdown 2)*
- **Output Path:** `Assets/_Project/Art/Cards/UMB_003.png`
- **Base Art Prompt:**
  > High-fantasy digital trading card game relic illustration, 2D painterly anime-fantasy style, ornate wrought-iron gothic lantern burning with an eerie spectral teal soul-flame hanging from a crooked iron post over a cracked obsidian gravestone, wispy violet spirits curling toward the glass panes, ruined gothic crypt arches in moonlit mist, obsidian violet spectral teal and pale silver palette, eerie moonlight with glowing teal under-lighting, crisp silhouette, vertical 3:4 composition, dark violet night sky in upper 15%, deep shadowed graveyard earth in lower 25%, no text, no card frame
- **Evolved / `[Optional Showcase Variant]` Direction:**
  > *(Relic — not evolvable in match.)* Optional Showcase direction: lantern glass cracking open with an intense teal-and-white vortex of bound souls escaping upward, sharper teal rim illumination along wet ironwork.
- **Provenance Tag:** `PROV-ID: UMB_003 | GEN: PreGen-AI-2D | STYLE: GDD-Umbral-v1 | HUMAN_EDIT: SafeZone-Crop | DISCLOSURE: Steam/Play-PreGen`

#### `UMB_006` — Crimson Duchess *(Unit · Epic · 4 Mana · 4/3 → 5/4 · Evolved Drain)*
- **Output Paths:** `Assets/_Project/Art/Cards/UMB_006.png` · `Assets/_Project/Art/Cards/UMB_006_evo.png`
- **Base Art Prompt:**
  > High-fantasy digital trading card game illustration, 2D painterly anime-fantasy style, aristocratic pale vampire duchess in sweeping obsidian-and-blood-crimson velvet gown with silver filigree collar holding a crystalline chalice of swirling crimson mist inside a shattered gothic stained-glass cathedral, silver hair catching pale moonlight, obsidian violet blood crimson and spectral teal color scheme, dramatic cool moonlight rim light contrasted with glowing crimson chalice glow, crisp character silhouette, vertical 3:4 medium portrait, arched cathedral shadows in upper 15%, dark velvet folds in lower 25%, no text, no card frame
- **Evolved (`_evo`) Variant Art Direction:**
  > Dramatic sweeping diagonal framing; the Duchess rises mid-air as her crimson gown erupts into spectral blood-red ribbons and golden-white Aether lightning; she points one gloved hand forward unleashing a razor lance of siphoning crimson-teal magic (`OnEvolve: DamageUnit(3)` + `Drain`), razor-bright white-gold Aether rim light carving her silhouette against shattered gothic glass.
- **Provenance Tag:** `PROV-ID: UMB_006(+_evo) | GEN: PreGen-AI-2D | STYLE: GDD-Umbral-v1 | HUMAN_EDIT: SafeZone-Crop+RimPass | DISCLOSURE: Steam/Play-PreGen`

#### `UMB_010` — Vespera Blood Queen *(Unit · Legendary · 8 Mana · 7/7 → 8/8 · Drain)*
- **Output Paths:** `Assets/_Project/Art/Cards/UMB_010.png` · `Assets/_Project/Art/Cards/UMB_010_evo.png`
- **Base Art Prompt:**
  > High-fantasy digital trading card game legendary illustration, 2D painterly anime-fantasy style, regal undead blood queen enthroned atop a towering jagged obsidian-and-bone throne wearing a floating crown of crimson crystal shards, skeletal royal courtiers kneeling in spectral mist below, towering gothic crypt vault and blood moon through broken stained glass, obsidian violet blood crimson and ghostly teal palette, dramatic volumetric moonlight and ruby glow, ultra-detailed brushwork, vertical 3:4 composition with clear upper-center focal headroom and dark foreground throne steps in lower 25%, no text, no card frame
- **Evolved (`_evo`) Variant Art Direction:**
  > Vespera stands imperiously off her throne in an ascended low-angle framing; her crown blazes with blinding golden-white Aether energy intertwined with luminous crimson soul-streams swirling back into her outstretched scepter (`OnEvolve: HealLeader(5)`), shattered bone chains orbiting in high-contrast rim light, dynamic wind and floating crimson-gold sparks engineered to shine under the `Legendary` prismatic holographic shader.
- **Provenance Tag:** `PROV-ID: UMB_010(+_evo) | GEN: PreGen-AI-2D | STYLE: GDD-Umbral-v1 | HUMAN_EDIT: SafeZone-Crop+ParallaxPrep | DISCLOSURE: Steam/Play-PreGen`

---

### Faction 3: Sylvan Conclave *(Lush Emerald, Warm Amber, Moss Gold)*

#### `SYL_006` — Thornweaver Adept *(Unit · Rare · 4 Mana · 3/4 → 5/6 · Evolved Bane)*
- **Output Paths:** `Assets/_Project/Art/Cards/SYL_006.png` · `Assets/_Project/Art/Cards/SYL_006_evo.png`
- **Base Art Prompt:**
  > High-fantasy digital trading card game illustration, 2D painterly anime-fantasy style, agile elven thornweaver druid in layered emerald-and-bark armor weaving glowing living bramble vines between gloved hands in an ancient moss-draped forest ruin, golden-amber runic thorns coiling around her arms, lush emerald warm amber and moss gold color scheme, dappled forest canopy sunbeams and glowing pollen spores, crisp silhouette with sunlit rim lighting, vertical 3:4 portrait, misty green canopy in upper 15%, dark forest floor shadows in lower 25%, no text, no card frame
- **Evolved (`_evo`) Variant Art Direction:**
  > Kinetic forward lunge in Dutch-angle framing; her bramble vines burst into venomous luminous emerald-and-gold Aether briars (`Bane` + `OnEvolve: DamageUnit(2)`) shooting diagonally across the frame with glowing amber venom droplets and blazing golden-white Aether rim light slicing through dark woodland foliage.
- **Provenance Tag:** `PROV-ID: SYL_006(+_evo) | GEN: PreGen-AI-2D | STYLE: GDD-Sylvan-v1 | HUMAN_EDIT: SafeZone-Crop+RimPass | DISCLOSURE: Steam/Play-PreGen`

#### `SYL_008` — Zephyr Matriarch *(Unit · Epic · 6 Mana · 4/5 → 6/7 · Haste)*
- **Output Paths:** `Assets/_Project/Art/Cards/SYL_008.png` · `Assets/_Project/Art/Cards/SYL_008_evo.png`
- **Base Art Prompt:**
  > High-fantasy digital trading card game illustration, 2D painterly anime-fantasy style, majestic high-fae matriarch with iridescent crystalline butterfly-leaf wings soaring above an endless sunlit emerald forest canopy, swirling wind currents carrying glowing amber forest wisps and floating petals, flowing emerald silk robes with gold filigree, lush emerald warm amber and bright sunlit jade palette, radiant high-altitude golden sunlight and luminous wing backlighting, vertical 3:4 portrait, open sunlit sky in upper 15%, deep shadowed treetops in lower 25%, no text, no card frame
- **Evolved (`_evo`) Variant Art Direction:**
  > High-velocity diving spiral pose (`Haste`); her crystalline wings flare wide into radiant prism-gold Aether light as a cyclone of luminous emerald leaves and sparkling golden wisps explodes outward (`OnEvolve: BounceAlly + Summon Wisp`), dramatic motion-swept hair and strong golden-white rim glow.
- **Provenance Tag:** `PROV-ID: SYL_008(+_evo) | GEN: PreGen-AI-2D | STYLE: GDD-Sylvan-v1 | HUMAN_EDIT: SafeZone-Crop+RimPass | DISCLOSURE: Steam/Play-PreGen`

#### `SYL_010` — Elder Worldtree *(Unit · Legendary · 8 Mana · 6/8 → 7/9 · Ward)*
- **Output Paths:** `Assets/_Project/Art/Cards/SYL_010.png` · `Assets/_Project/Art/Cards/SYL_010_evo.png`
- **Base Art Prompt:**
  > High-fantasy digital trading card game legendary illustration, 2D painterly anime-fantasy style, colossal ancient living World-Tree treant titan with towering crystalline amber antlers, mossy bark plates inlaid with glowing emerald life-runes, miniature waterfalls and glowing wisps drifting through its massive branches, towering over a mist-filled ancient valley, lush emerald warm amber and moss gold palette, monumental sunbeams breaking through clouds with vivid rim lighting, rich painterly brushwork, vertical 3:4 framing, bright sky space in upper 15%, shadowed root base in lower 25%, no text, no card frame
- **Evolved (`_evo`) Variant Art Direction:**
  > Monumental upward camera tilt as the Elder Worldtree awakens in full Ascension—its crystalline antlers ignite like a golden-white Aether crown pulsing a massive shockwave of emerald-gold blossoms and floating Evolution light shards across the valley (`OnEvolve: GainEP(1) + BuffAllAllies(+1/+1)`), intense radiant rim lighting built to pop with `Legendary` parallax and particle sparkles.
- **Provenance Tag:** `PROV-ID: SYL_010(+_evo) | GEN: PreGen-AI-2D | STYLE: GDD-Sylvan-v1 | HUMAN_EDIT: SafeZone-Crop+ParallaxPrep | DISCLOSURE: Steam/Play-PreGen`

---

### Faction 4: Pyroclast Empire *(Molten Crimson, Volcanic Orange, Ash Black)*

#### `PYR_002` — Obsidian Brute *(Unit · Common · 2 Mana · 2/4 → 4/6)*
- **Output Paths:** `Assets/_Project/Art/Cards/PYR_002.png` · `Assets/_Project/Art/Cards/PYR_002_evo.png`
- **Base Art Prompt:**
  > High-fantasy digital trading card game illustration, 2D painterly anime-fantasy style, hulking volcanic brute clad in jagged black obsidian plate armor with glowing molten orange magma cracks pulsing beneath his chest and gauntlets, gripping a forged iron war-maul on a smoking basalt ridge, molten crimson volcanic orange and ash black color scheme, fiery under-lighting from lava fissures and hot ember rim light, bold readable silhouette, vertical 3:4 medium portrait, smoky ash sky in upper 15%, dark basalt ground in lower 25%, no text, no card frame
- **Evolved (`_evo`) Variant Art Direction:**
  > Explosive forward roar as the brute shatters his own obsidian chestplate (`OnEvolve: DamageSelf(1); BuffSelf(+2/+0)`), unleashing blinding white-hot Aether-magma fissures across his arms and war-maul; intense orange-gold volcanic rim light, flying volcanic shards, tight aggressive Dutch-tilt framing.
- **Provenance Tag:** `PROV-ID: PYR_002(+_evo) | GEN: PreGen-AI-2D | STYLE: GDD-Pyroclast-v1 | HUMAN_EDIT: SafeZone-Crop+RimPass | DISCLOSURE: Steam/Play-PreGen`

#### `PYR_006` — Forgeheart Idol *(Relic · Epic · 4 Mana · Countdown 3)*
- **Output Path:** `Assets/_Project/Art/Cards/PYR_006.png`
- **Base Art Prompt:**
  > High-fantasy digital trading card game relic illustration, 2D painterly anime-fantasy style, towering runed obsidian-and-iron forge idol housing a floating pulsing molten magma heart suspended in chains atop a charcoal volcanic altar, glowing magma runes radiating heat waves and rising embers, molten crimson volcanic orange and ash black palette, fierce fiery core illumination with sharp rim reflections on blackened steel, vertical 3:4 composition, dark ash haze in upper 15%, shadowed altar base in lower 25%, no text, no card frame
- **Evolved / `[Optional Showcase Variant]` Direction:**
  > *(Relic — not evolvable in match.)* Optional Epic Showcase direction: iron binding chains snapping white-hot as the magma core goes supercritical with cascading molten arcs (foreshadowing its `OnDeath: DamageAllEnemyUnits(2)` detonation), rich contrast for the `Epic` shimmer shader.
- **Provenance Tag:** `PROV-ID: PYR_006 | GEN: PreGen-AI-2D | STYLE: GDD-Pyroclast-v1 | HUMAN_EDIT: SafeZone-Crop | DISCLOSURE: Steam/Play-PreGen`

#### `PYR_010` — Ignivar Apex Dragon *(Unit · Legendary · 8 Mana · 7/6 → 10/7 · Haste)*
- **Output Paths:** `Assets/_Project/Art/Cards/PYR_010.png` · `Assets/_Project/Art/Cards/PYR_010_evo.png`
- **Base Art Prompt:**
  > High-fantasy digital trading card game legendary illustration, 2D painterly anime-fantasy style, colossal elder volcanic apex dragon with jagged obsidian-and-molten-crimson scales, burning magma veins tracing enormous bat-like wings, roaring above an erupting basalt caldera sky filled with glowing embers and ash lightning, molten crimson volcanic orange and charcoal black palette, dramatic volcanic backlight and fierce golden-orange rim light along horns and wings, epic dynamic composition, vertical 3:4 portrait, fiery ash clouds in upper 15%, dark volcano crags in lower 25%, no text, no card frame
- **Evolved (`_evo`) Variant Art Direction:**
  > Cataclysmic head-on swooping dive (`10/7 Haste` + `OnEvolve: DamageLeader(2)`); Ignivar's jaws and wing edges superheat into blinding white-gold Aether solar plasma tearing through black volcanic storm clouds, jagged golden-white arcane runes encircling his horns, extreme high-contrast specular lighting crafted for `Legendary` holographic parallax and ember particles.
- **Provenance Tag:** `PROV-ID: PYR_010(+_evo) | GEN: PreGen-AI-2D | STYLE: GDD-Pyroclast-v1 | HUMAN_EDIT: SafeZone-Crop+ParallaxPrep | DISCLOSURE: Steam/Play-PreGen`

---

### Faction 5: Astral Sanctum *(Deep Sapphire, Astral Silver, Violet Starlight)*

#### `AST_001` — Star Pupil *(Unit · Common · 1 Mana · 1/2 → 3/4 · Attune)*
- **Output Paths:** `Assets/_Project/Art/Cards/AST_001.png` · `Assets/_Project/Art/Cards/AST_001_evo.png`
- **Base Art Prompt:**
  > High-fantasy digital trading card game illustration, 2D painterly anime-fantasy style, young arcane star-seer apprentice in midnight sapphire robes trimmed with astral silver embroidery holding a levitating brass astrolabe glowing with miniature constellations inside a crystal observatory balcony, deep sapphire astral silver and violet starlight palette, ethereal starfield bloom and crisp cyan rim lighting, clean readable silhouette, vertical 3:4 medium portrait, starry night sky in upper 15%, dark stone balcony in lower 25%, no text, no card frame
- **Evolved (`_evo`) Variant Art Direction:**
  > Elevated confident casting stance; the brass astrolabe unfolds into expansive spinning golden-white and sapphire celestial rings encircling the pupil, eyes aglow with starlight, billowing robes lit by intense golden-white Aether rim light and swirling arcane star-charts (`OnEvolve: Draw(1)`).
- **Provenance Tag:** `PROV-ID: AST_001(+_evo) | GEN: PreGen-AI-2D | STYLE: GDD-Astral-v1 | HUMAN_EDIT: SafeZone-Crop+RimPass | DISCLOSURE: Steam/Play-PreGen`

#### `AST_005` — Clockwork Foundry *(Relic · Epic · 4 Mana · Countdown 3)*
- **Output Path:** `Assets/_Project/Art/Cards/AST_005.png`
- **Base Art Prompt:**
  > High-fantasy digital trading card game relic illustration, 2D painterly anime-fantasy style, grand arcane clockwork foundry tower interior with interlocking levitating brass gears, glowing sapphire crystal energy conduits, and a half-assembled brass automaton suspended in violet starlight beams, deep sapphire astral silver warm brass and violet starlight palette, crisp cyan-blue arcane glow and warm metallic rim highlights, vertical 3:4 composition, open starlit vaulted ceiling in upper 15%, dark stone foundry floor in lower 25%, no text, no card frame
- **Evolved / `[Optional Showcase Variant]` Direction:**
  > *(Relic — not evolvable in match.)* Optional Epic Showcase direction: clockwork rings spinning at overdrive velocity with radiant sapphire-gold spark trails as two gleaming Brass Automatons step from the arcane forge gate, tailored for the `Epic` shimmer shader.
- **Provenance Tag:** `PROV-ID: AST_005 | GEN: PreGen-AI-2D | STYLE: GDD-Astral-v1 | HUMAN_EDIT: SafeZone-Crop | DISCLOSURE: Steam/Play-PreGen`

#### `AST_006` — Chrono Warden *(Unit · Rare · 4 Mana · 3/4 → 5/6 · Ward)*
- **Output Paths:** `Assets/_Project/Art/Cards/AST_006.png` · `Assets/_Project/Art/Cards/AST_006_evo.png`
- **Base Art Prompt:**
  > High-fantasy digital trading card game illustration, 2D painterly anime-fantasy style, stoic armored chronomancer knight in sleek astral-silver and deep-sapphire plate armor gripping an ornate towering brass-and-crystal time key halberd in front of a glowing celestial clockface portal, deep sapphire astral silver and violet starlight palette, luminous cyan arcane backlighting and razor-sharp metallic rim light, commanding defensive silhouette (`Ward`), vertical 3:4 portrait, starry archway in upper 15%, dark crystal steps in lower 25%, no text, no card frame
- **Evolved (`_evo`) Variant Art Direction:**
  > Dynamic angled strike as the Chrono Warden turns the giant time key mid-air, shattering the celestial clockface behind him into suspended golden-white Aether glass shards and reversing time-rings (`OnEvolve: BounceEnemy + Draw(1)`), dramatic golden-white and cyan dual rim lighting.
- **Provenance Tag:** `PROV-ID: AST_006(+_evo) | GEN: PreGen-AI-2D | STYLE: GDD-Astral-v1 | HUMAN_EDIT: SafeZone-Crop+RimPass | DISCLOSURE: Steam/Play-PreGen`

---

## 3. Neutral Standout, Tabletop Playmat & Card Back

### `NEU_007` — Ascension Rite *(Neutral · Spell · Epic · 4 Mana · Free Auto-Evolve)*
- **Output Path:** `Assets/_Project/Art/Cards/NEU_007.png`
- **Base Art Prompt:**
  > High-fantasy digital trading card game iconic spell illustration, 2D painterly anime-fantasy style, radiant crystalline World-Spire Aether shard levitating and ascending above an ancient weathered bronze-and-stone ritual circle atop a misty mountain peak, five faint distant color ribbons (gold, violet, emerald, crimson, sapphire) converging into a blinding golden-white pillar of Ascension energy, slate bronze parchment cream steel gray and radiant Aether gold palette, dramatic volumetric golden-white rim glow and rising rune embers, vertical 3:4 composition, luminous cloudbreak in upper 15%, dark mossy megalith stones in lower 25%, no text, no card frame
- **Optional Showcase / Foil Variant Direction:**
  > *(Spell — not evolvable in match.)* High-contrast golden-white Aether core and metallic stone-rune edges specifically balanced to glow vibrantly under `Epic` animated foil shimmer.
- **Provenance Tag:** `PROV-ID: NEU_007 | GEN: PreGen-AI-2D | STYLE: GDD-Neutral-v1 | HUMAN_EDIT: SafeZone-Crop | DISCLOSURE: Steam/Play-PreGen`

### Aethercrown Tabletop Playmat *(16:9 · 1920 x 1080 px)*
- **Output Path:** `Assets/_Project/Art/Board/BG_Aethercrown_Playmat.png`
- **Design Intent:** Strictly **low visual noise and low-to-mid luminance (12%–26% brightness in center lanes)** so bright card frames, Ward/Barrier icons, targeting arrows, and Epic/Legendary holographic foil shaders command 100% visual hierarchy.
- **Generation Prompt:**
  > Top-down orthogonal 2D fantasy trading card game battleground playmat, dark weathered slate stone table surface inlaid with subtle brushed burnished-gold arcane astrolabe rings and delicate hairline geometric constellation etchings, very faint centered horizontal battle line dividing top and bottom halves, five subtle recessed gilded slot markers aligned evenly across the upper middle and lower middle lanes, soft dark vignette along outer corners with faint carved citadel stone filigree, ultra-clean uncluttered low-contrast dark slate charcoal and muted antique gold palette, soft even overhead ambient lighting, painterly 2D game UI background asset, 16:9 widescreen, no cards, no characters, no bright glare in center, no text, no logos
- **Provenance Tag:** `PROV-ID: BG_Aethercrown_Playmat | GEN: PreGen-AI-2D | SPEC: 1920x1080-16x9 | HUMAN_EDIT: BrightnessClamp+LaneAlignment | DISCLOSURE: Steam/Play-PreGen`

### Aethercrown Card Back *(3:4 Vertical · 1024 x 1365 px)*
- **Output Path:** `Assets/_Project/Art/Cards/Aethercrown_CardBack.png`
- **Design Intent:** Iconic, crisp at small Deck-stack & Opponent-Hand scale, vertically symmetrical so upside-down opponent hand cards look intentional and regal.
- **Generation Prompt:**
  > Symmetrical high-fantasy digital trading card back design, 2D painterly ornate illustration, central glowing golden-white crystalline World-Spire crown sigil encased inside interlocking burnished gold astrolabe filigree rings over a deep midnight sapphire-slate textured enamel background, five tiny jewel-toned accent gems (gold, violet, emerald, crimson, sapphire) set symmetrically into the gilded border corners, intricate beveled antique gold filigree frame, dramatic subtle metallic specular sheen and crisp soft center glow, vertical 3:4 ratio, perfectly centered and top-to-bottom symmetrical, ultra-crisp game asset, no text, no letters, no watermark
- **Provenance Tag:** `PROV-ID: Aethercrown_CardBack | GEN: PreGen-AI-2D | SPEC: 1024x1365-3x4 | HUMAN_EDIT: SymmetryMirror+BorderAlign | DISCLOSURE: Steam/Play-PreGen`
