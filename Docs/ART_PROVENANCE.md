# Aethercrown: Ascension — Art Provenance Ledger

> **Status:** Active Compliance Ledger (Steam AI Disclosure & Studio IP Tracking)
> **Companions:** [`Docs/ART_VERTICAL_SLICE_SPEC.md`](ART_VERTICAL_SLICE_SPEC.md) · [`Docs/CARD_FRAME_AND_HUD_SPEC.md`](CARD_FRAME_AND_HUD_SPEC.md)
> **Intake Path (Card Art):** `Assets/_Project/Art/Cards/<CardId>.png` & `<CardId>_evo.png`
> **Intake Path (UI Frames):** `Assets/_Project/Art/UI/Frames/`

## Provenance Record Format
```text
PROV-ID | Asset Path | Source / Tool | Human Edits | License
```

## 1. UI Frames, Crests, Evolved Overlay, Aura & Scrims (Procedural Vertical Slice)

| PROV-ID | Asset Path | Source / Tool | Human / Code Edits | License |
| :--- | :--- | :--- | :--- | :--- |
| `PROV-UI-001` | `Assets/_Project/Art/UI/Frames/SPR_Frame_Solara.png` | Procedural Python/PIL vector silhouette (`512x683`) | Cathedral arch silhouette per Spec §1 | Studio-Owned |
| `PROV-UI-002` | `Assets/_Project/Art/UI/Frames/SPR_Frame_Umbral.png` | Procedural Python/PIL vector silhouette (`512x683`) | Gothic pointed arch + thorn corners + crack per Spec §1 | Studio-Owned |
| `PROV-UI-003` | `Assets/_Project/Art/UI/Frames/SPR_Frame_Sylvan.png` | Procedural Python/PIL vector silhouette (`512x683`) | Organic leaf-tip outline per Spec §1 | Studio-Owned |
| `PROV-UI-004` | `Assets/_Project/Art/UI/Frames/SPR_Frame_Pyroclast.png` | Procedural Python/PIL vector silhouette (`512x683`) | Fractured basalt + heavy base magma seams per Spec §1 | Studio-Owned |
| `PROV-UI-005` | `Assets/_Project/Art/UI/Frames/SPR_Frame_Astral.png` | Procedural Python/PIL vector silhouette (`512x683`) | 45-deg chamfered astrolabe + top arcs per Spec §1 | Studio-Owned |
| `PROV-UI-006` | `Assets/_Project/Art/UI/Frames/SPR_Frame_Neutral.png` | Procedural Python/PIL vector silhouette (`512x683`) | Plain rounded stone tablet per Spec §1 | Studio-Owned |
| `PROV-UI-007` | `Assets/_Project/Art/UI/Frames/SPR_Crest_*.png` (6 files) | Procedural Python/PIL vector glyphs (`128x128`) | Sun / Crescent / Sprout / Magma / Rings / Spire per Spec §1 | Studio-Owned |
| `PROV-UI-008` | `Assets/_Project/Art/UI/Frames/SPR_EvolvedOverlay.png` | Procedural Python/PIL vector overlay (`512x683`) | Shared 3-point white-gold crown notch + inner rim per Spec §2 | Studio-Owned |
| `PROV-UI-009` | `Assets/_Project/Art/UI/Frames/SPR_SlotAuraGlow.png` | Procedural Python/PIL Gaussian ellipse (`256x340`) | Shared slot-local board aura sprite tinted per Faction per Spec §2 | Studio-Owned |
| `PROV-UI-010` | `Assets/_Project/Art/UI/Frames/SPR_ScrimBottomGradient.png` | Procedural Python/PIL gradient (`64x256`) | Vertical `rgba(10,10,14,0.88) -> transparent` bottom scrim per Spec §4 | Studio-Owned |
| `PROV-UI-011` | `Assets/_Project/Art/UI/Frames/SPR_ScrimTopGradient.png` | Procedural Python/PIL gradient (`64x128`) | Flipped top name-bar gradient scrim per Spec §4 | Studio-Owned |

## 2. Card Portrait Intake (`Assets/_Project/Art/Cards/`)

*(Append one row per imported `<CardId>.png` / `<CardId>_evo.png` dropped by Edison from AI Studio.)*

| PROV-ID | Asset Path | Source / Model | Human Edits | License |
| :--- | :--- | :--- | :--- | :--- |
| *(pending)* | `Assets/_Project/Art/Cards/<CardId>.png` | AI Studio / PreGen-AI-2D | Crop 3:4, color-grade, dark bottom 25% | Commercial-Studio-Owned |
