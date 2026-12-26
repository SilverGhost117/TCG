using System;
using System.Globalization;
using System.Text;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Simulation;
using UnityEngine;

namespace Aethercrown.Unity.Tabletop
{
    /// <summary>
    /// Display context for <see cref="CardVisualController"/>.
    /// Enforces Spec §0.3 ("Board != Hand"): board units show portrait, stats, crest, and keyword icons only;
    /// full rules text and sub-faction glyphs live in Hand and Inspect views.
    /// </summary>
    public enum CardDisplayMode
    {
        Hand = 0,
        Board = 1,
        Inspect = 2
    }

    /// <summary>
    /// Targeting state applied to a <see cref="TabletopSlotView"/> during play/attack/evolve selection.
    /// Per Spec §2, non-None targeting states override and suppress the Evolved board aura pulse.
    /// </summary>
    public enum SlotTargetingState
    {
        None = 0,
        LegalTarget = 1,
        WardBlocker = 2,
        IllegalDimmed = 3
    }

    /// <summary>
    /// Pure enum-driven visual theme and typography lookup for Docs/CARD_FRAME_AND_HUD_SPEC.md (§1, §2, §4).
    /// Driven strictly from <see cref="Faction"/>, <see cref="SubFaction"/>, <see cref="Rarity"/>, and
    /// <see cref="KeywordMask"/> enums with zero per-card UI special cases.
    /// </summary>
    public static class CardFrameTheme
    {
        /// <summary>Off-white rules body color (#F5EFE2) for >= 7:1 contrast on the dark bottom-32% scrim.</summary>
        public static readonly Color RulesBodyColor = new Color(0.961f, 0.937f, 0.886f, 1f);

        /// <summary>White-gold Ascended trim &amp; crown notch accent color (#FFF2C4).</summary>
        public static readonly Color AscendedWhiteGoldColor = new Color(1.0f, 0.949f, 0.769f, 1f);

        /// <summary>Escalated gold edge color for Evolved stat badges (#F2C94C).</summary>
        public static readonly Color EvolvedStatGoldColor = new Color(0.949f, 0.788f, 0.298f, 1f);

        /// <summary>Buffed / cost-reduced stat numeral tint (green).</summary>
        public static readonly Color BuffedStatColor = new Color(0.38f, 0.92f, 0.52f, 1f);

        /// <summary>Damaged Health / cost-increased stat numeral tint (red).</summary>
        public static readonly Color PenalizedStatColor = new Color(0.96f, 0.36f, 0.34f, 1f);

        /// <summary>Base/unmodified stat numeral tint (white).</summary>
        public static readonly Color BaseStatColor = Color.white;

        private readonly struct KeywordTokenSpec
        {
            public readonly string Word;
            public readonly string Icon;

            public KeywordTokenSpec(string word, string icon)
            {
                Word = word;
                Icon = icon;
            }
        }

        private static readonly KeywordTokenSpec[] HighlightedKeywords =
        {
            new KeywordTokenSpec("Ward", "🛡"),
            new KeywordTokenSpec("Barrier", "◯"),
            new KeywordTokenSpec("Bane", "☠"),
            new KeywordTokenSpec("Drain", "▲"),
            new KeywordTokenSpec("Haste", "»"),
            new KeywordTokenSpec("Rush", "›"),
            new KeywordTokenSpec("Stealth", "◌"),
            new KeywordTokenSpec("Countdown", "⌛"),
            new KeywordTokenSpec("Attune", "✦"),
            new KeywordTokenSpec("Soulcraft", "🔥"),
            new KeywordTokenSpec("Rally", "⚔"),
            new KeywordTokenSpec("Flourish", "✿"),
            new KeywordTokenSpec("Apex", "★")
        };

        /// <summary>
        /// Returns the primary high-contrast faction accent color (used for hairline, keyword highlights, and mana gem tint).
        /// </summary>
        public static Color GetFactionAccentColor(Faction faction)
        {
            switch (faction)
            {
                case Faction.Solara:
                    return new Color(0.941f, 0.753f, 0.306f, 1f); // #F0C04E
                case Faction.Umbral:
                    return new Color(0.282f, 0.878f, 0.745f, 1f); // #48E0BE spectral teal
                case Faction.Sylvan:
                    return new Color(0.322f, 0.831f, 0.471f, 1f); // #52D478 emerald
                case Faction.Pyroclast:
                    return new Color(0.957f, 0.416f, 0.157f, 1f); // #F46A28 volcanic orange
                case Faction.Astral:
                    return new Color(0.510f, 0.722f, 1.000f, 1f); // #82B8FF astral sapphire
                default:
                    return new Color(0.824f, 0.745f, 0.596f, 1f); // #D2BE98 parchment bronze
            }
        }

        /// <summary>
        /// Returns the HTML hex string (with leading '#') for the faction accent color in Unity rich text.
        /// </summary>
        public static string GetFactionAccentHex(Faction faction)
        {
            switch (faction)
            {
                case Faction.Solara:
                    return "#F0C04E";
                case Faction.Umbral:
                    return "#48E0BE";
                case Faction.Sylvan:
                    return "#52D478";
                case Faction.Pyroclast:
                    return "#F46A28";
                case Faction.Astral:
                    return "#82B8FF";
                default:
                    return "#D2BE98";
            }
        }

        /// <summary>
        /// Returns the faction-tinted slot-local Evolved board aura color (RGB with white-gold blend; alpha controlled per frame).
        /// </summary>
        public static Color GetFactionBoardAuraColor(Faction faction, float alpha = 0.45f)
        {
            Color accent = GetFactionAccentColor(faction);
            return new Color(
                Mathf.Lerp(accent.r, 1.0f, 0.25f),
                Mathf.Lerp(accent.g, 0.94f, 0.25f),
                Mathf.Lerp(accent.b, 0.72f, 0.20f),
                Mathf.Clamp(alpha, 0f, 1f));
        }

        /// <summary>
        /// Returns the faction crest symbol fallback when sprite assets are unavailable in headless/test runs.
        /// </summary>
        public static string GetFactionCrestGlyph(Faction faction)
        {
            switch (faction)
            {
                case Faction.Solara:
                    return "☀";
                case Faction.Umbral:
                    return "☾";
                case Faction.Sylvan:
                    return "✿";
                case Faction.Pyroclast:
                    return "◆";
                case Faction.Astral:
                    return "✦";
                default:
                    return "◈";
            }
        }

        /// <summary>
        /// Returns the small 12 px sub-faction glyph mark defined in Spec §1 (empty for Neutral / Universal).
        /// </summary>
        public static string GetSubFactionGlyph(SubFaction subFaction)
        {
            switch (subFaction)
            {
                // Solara Dominion
                case SubFaction.DawnbladeVanguard:
                    return "⚔";
                case SubFaction.AegisCitadel:
                    return "🛡";
                case SubFaction.RadiantChoir:
                    return "♪";

                // Umbral Covenant
                case SubFaction.OssuaryLegion:
                    return "☠";
                case SubFaction.CrimsonCourt:
                    return "♦";
                case SubFaction.GrimHarvest:
                    return "🔥";

                // Sylvan Conclave
                case SubFaction.FaeZephyr:
                    return "✧";
                case SubFaction.GrovebornTitans:
                    return "✿";
                case SubFaction.ThornweaverCircle:
                    return "✹";

                // Pyroclast Empire
                case SubFaction.CinderwingBrood:
                    return "☄";
                case SubFaction.EmberforgeArsenal:
                    return "⚒";
                case SubFaction.ObsidianVanguard:
                    return "◆";

                // Astral Sanctum
                case SubFaction.StarweaverOrder:
                    return "★";
                case SubFaction.ClockworkFoundry:
                    return "⚙";
                case SubFaction.ChronoSpire:
                    return "⌛";

                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// Formats a human-readable SubFaction name (splitting PascalCase) or empty string for Universal.
        /// </summary>
        public static string GetSubFactionDisplayName(SubFaction subFaction)
        {
            if (subFaction == SubFaction.Universal)
            {
                return string.Empty;
            }

            string raw = subFaction.ToString();
            var sb = new StringBuilder(raw.Length + 4);
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (i > 0 && char.IsUpper(ch))
                {
                    sb.Append(' ');
                }

                sb.Append(ch);
            }

            return sb.ToString();
        }

        /// <summary>
        /// Formats the Type ribbon ("Type — Sub-Faction" or "Type") per Spec §1.
        /// </summary>
        public static string FormatTypeRibbon(CardType cardType, SubFaction subFaction)
        {
            string subName = GetSubFactionDisplayName(subFaction);
            return string.IsNullOrEmpty(subName)
                ? cardType.ToString()
                : cardType.ToString() + " — " + subName;
        }

        /// <summary>
        /// Returns the rarity gem tint color for the bottom-center rarity gem.
        /// </summary>
        public static Color GetRarityGemColor(Rarity rarity)
        {
            switch (rarity)
            {
                case Rarity.Rare:
                    return new Color(0.32f, 0.68f, 0.98f, 1f);
                case Rarity.Epic:
                    return new Color(0.74f, 0.36f, 0.96f, 1f);
                case Rarity.Legendary:
                    return new Color(1.00f, 0.82f, 0.28f, 1f);
                default:
                    return new Color(0.68f, 0.66f, 0.62f, 1f);
            }
        }

        /// <summary>
        /// Formats active combat keywords into at most 3 icon-prefixed chips plus a "+n" overflow indicator (Spec §1).
        /// </summary>
        public static string FormatKeywordIconsWithOverflow(KeywordMask mask, int maxVisible = 3)
        {
            if (mask == KeywordMask.None)
            {
                return string.Empty;
            }

            if (maxVisible < 1)
            {
                maxVisible = 3;
            }

            var sb = new StringBuilder(64);
            int totalFound = 0;
            int shown = 0;

            AppendKeywordChip(sb, mask, KeywordMask.Ward, "🛡Ward", maxVisible, ref totalFound, ref shown);
            AppendKeywordChip(sb, mask, KeywordMask.Barrier, "◯Barrier", maxVisible, ref totalFound, ref shown);
            AppendKeywordChip(sb, mask, KeywordMask.Bane, "☠Bane", maxVisible, ref totalFound, ref shown);
            AppendKeywordChip(sb, mask, KeywordMask.Drain, "▲Drain", maxVisible, ref totalFound, ref shown);
            AppendKeywordChip(sb, mask, KeywordMask.Haste, "»Haste", maxVisible, ref totalFound, ref shown);
            AppendKeywordChip(sb, mask, KeywordMask.Rush, "›Rush", maxVisible, ref totalFound, ref shown);
            AppendKeywordChip(sb, mask, KeywordMask.Stealth, "◌Stealth", maxVisible, ref totalFound, ref shown);
            AppendKeywordChip(sb, mask, KeywordMask.Countdown, "⌛Countdown", maxVisible, ref totalFound, ref shown);
            AppendKeywordChip(sb, mask, KeywordMask.Attune, "✦Attune", maxVisible, ref totalFound, ref shown);

            int overflow = totalFound - shown;
            if (overflow > 0)
            {
                sb.Append(" +");
                sb.Append(overflow.ToString(CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        /// <summary>
        /// Formats card rules text for Unity rich text per Spec §4:
        /// bolds keywords in the faction accent color with an inline icon on first mention, and bolds numbers in white.
        /// </summary>
        public static string FormatRichRulesText(string rawText, Faction faction)
        {
            if (string.IsNullOrEmpty(rawText))
            {
                return string.Empty;
            }

            string accentHex = GetFactionAccentHex(faction);
            bool[] keywordSeen = new bool[HighlightedKeywords.Length];
            var sb = new StringBuilder(rawText.Length + 64);

            int i = 0;
            int len = rawText.Length;
            while (i < len)
            {
                char ch = rawText[i];

                // Match signed or unsigned stat/damage numbers (e.g. +2/+2, 3, -1)
                if (char.IsDigit(ch) ||
                    ((ch == '+' || ch == '-') && i + 1 < len && char.IsDigit(rawText[i + 1])))
                {
                    int start = i;
                    i++;
                    while (i < len && (char.IsDigit(rawText[i]) || (rawText[i] == '/' && i + 1 < len && (char.IsDigit(rawText[i + 1]) || rawText[i + 1] == '+' || rawText[i + 1] == '-'))))
                    {
                        if (rawText[i] == '/' && i + 1 < len && (rawText[i + 1] == '+' || rawText[i + 1] == '-'))
                        {
                            i += 2;
                        }
                        else
                        {
                            i++;
                        }
                    }

                    sb.Append("<b><color=#FFFFFF>");
                    sb.Append(rawText, start, i - start);
                    sb.Append("</color></b>");
                    continue;
                }

                // Match whole-word keywords (case-insensitive)
                if (char.IsLetter(ch))
                {
                    int start = i;
                    while (i < len && char.IsLetter(rawText[i]))
                    {
                        i++;
                    }

                    int wordLen = i - start;
                    int kwIndex = MatchKeywordIndex(rawText, start, wordLen);
                    if (kwIndex >= 0)
                    {
                        sb.Append("<b><color=");
                        sb.Append(accentHex);
                        sb.Append('>');
                        if (!keywordSeen[kwIndex])
                        {
                            keywordSeen[kwIndex] = true;
                            sb.Append(HighlightedKeywords[kwIndex].Icon);
                            sb.Append(' ');
                        }

                        sb.Append(rawText, start, wordLen);
                        sb.Append("</color></b>");
                    }
                    else
                    {
                        sb.Append(rawText, start, wordLen);
                    }

                    continue;
                }

                sb.Append(ch);
                i++;
            }

            return sb.ToString();
        }

        /// <summary>
        /// Computes the stat numeral color for Mana cost (green = reduced, red = increased, white = printed).
        /// </summary>
        public static Color GetManaNumeralColor(int currentManaCost, int printedManaCost)
        {
            if (currentManaCost < printedManaCost)
            {
                return BuffedStatColor;
            }

            if (currentManaCost > printedManaCost)
            {
                return PenalizedStatColor;
            }

            return BaseStatColor;
        }

        /// <summary>
        /// Computes the stat numeral color for Attack (green = buffed above printed state, red = reduced, white = base).
        /// </summary>
        public static Color GetAttackNumeralColor(int currentAttack, int statePrintedAttack)
        {
            if (currentAttack > statePrintedAttack)
            {
                return BuffedStatColor;
            }

            if (currentAttack < statePrintedAttack)
            {
                return PenalizedStatColor;
            }

            return BaseStatColor;
        }

        /// <summary>
        /// Computes the stat numeral color for Health (red = damaged below MaxHealth, green = buffed above printed state, white = base).
        /// </summary>
        public static Color GetHealthNumeralColor(int currentHealth, int maxHealth, int statePrintedHealth)
        {
            if (currentHealth < maxHealth)
            {
                return PenalizedStatColor;
            }

            if (maxHealth > statePrintedHealth)
            {
                return BuffedStatColor;
            }

            return BaseStatColor;
        }

        private static int MatchKeywordIndex(string text, int start, int length)
        {
            for (int k = 0; k < HighlightedKeywords.Length; k++)
            {
                string word = HighlightedKeywords[k].Word;
                if (word.Length == length &&
                    string.Compare(text, start, word, 0, length, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    return k;
                }
            }

            return -1;
        }

        private static void AppendKeywordChip(
            StringBuilder sb,
            KeywordMask mask,
            KeywordMask bit,
            string chip,
            int maxVisible,
            ref int totalFound,
            ref int shown)
        {
            if (!KeywordMaskHelper.Has(mask, bit))
            {
                return;
            }

            totalFound++;
            if (shown < maxVisible)
            {
                if (sb.Length > 0)
                {
                    sb.Append(' ');
                }

                sb.Append(chip);
                shown++;
            }
        }
    }
}
