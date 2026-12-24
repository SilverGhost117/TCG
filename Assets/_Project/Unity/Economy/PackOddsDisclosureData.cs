using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Aethercrown.Core.Cards;

namespace Aethercrown.Unity.Economy
{
    /// <summary>
    /// Immutable drop-rate percentages for a pack slot group (summing to 100%).
    /// </summary>
    public readonly struct SlotOddsPercentages
    {
        public int CommonPercent { get; }
        public int RarePercent { get; }
        public int EpicPercent { get; }
        public int LegendaryPercent { get; }

        public SlotOddsPercentages(int commonPercent, int rarePercent, int epicPercent, int legendaryPercent)
        {
            CommonPercent = commonPercent;
            RarePercent = rarePercent;
            EpicPercent = epicPercent;
            LegendaryPercent = legendaryPercent;
        }
    }

    /// <summary>
    /// Read-only randomized-item drop-rate, pity timer, and compliance disclosure snapshot
    /// parsed from Docs/PACK_ECONOMY.md (required for Google Play randomized items disclosure and Steam parity).
    /// </summary>
    public sealed class PackOddsDisclosureData
    {
        /// <summary>Default repository-relative path to the authoritative pack economy document.</summary>
        public const string DefaultRelativeDocPath = "Docs/PACK_ECONOMY.md";

        private static readonly Regex Slot14Regex = new Regex(
            @"Slots\s+1[–-]4[^|]*\|\s*(\d+)%\s*\|\s*(\d+)%\s*\|\s*(\d+)%\s*\|\s*(\d+)%",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex Slot5Regex = new Regex(
            @"Slot\s+5[^|]*\|\s*[^|]*\|\s*(\d+)%\s*\|\s*(\d+)%\s*\|\s*(\d+)%",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex EpicPityRegex = new Regex(
            @"Epic\s+pity:\s*(\d+)\s*packs",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        private static readonly Regex LegendaryPityRegex = new Regex(
            @"Legendary\s+pity:\s*(\d+)\s*packs",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        public string SourceLabel { get; }
        public int CardsPerPack { get; }
        public SlotOddsPercentages Slots1To4 { get; }
        public SlotOddsPercentages Slot5RarePlus { get; }
        public int EpicPityThreshold { get; }
        public int LegendaryPityThreshold { get; }
        public bool DuplicateProtectionEnabled { get; }
        public int DisenchantCommon { get; }
        public int DisenchantRare { get; }
        public int DisenchantEpic { get; }
        public int DisenchantLegendary { get; }
        public int CraftCommon { get; }
        public int CraftRare { get; }
        public int CraftEpic { get; }
        public int CraftLegendary { get; }

        public PackOddsDisclosureData(
            string sourceLabel,
            int cardsPerPack,
            SlotOddsPercentages slots1To4,
            SlotOddsPercentages slot5RarePlus,
            int epicPityThreshold,
            int legendaryPityThreshold,
            bool duplicateProtectionEnabled,
            int disenchantCommon,
            int disenchantRare,
            int disenchantEpic,
            int disenchantLegendary,
            int craftCommon,
            int craftRare,
            int craftEpic,
            int craftLegendary)
        {
            SourceLabel = sourceLabel ?? string.Empty;
            CardsPerPack = cardsPerPack;
            Slots1To4 = slots1To4;
            Slot5RarePlus = slot5RarePlus;
            EpicPityThreshold = epicPityThreshold;
            LegendaryPityThreshold = legendaryPityThreshold;
            DuplicateProtectionEnabled = duplicateProtectionEnabled;
            DisenchantCommon = disenchantCommon;
            DisenchantRare = disenchantRare;
            DisenchantEpic = disenchantEpic;
            DisenchantLegendary = disenchantLegendary;
            CraftCommon = craftCommon;
            CraftRare = craftRare;
            CraftEpic = craftEpic;
            CraftLegendary = craftLegendary;
        }

        /// <summary>
        /// Builds a read-only disclosure model from a <see cref="PackEconomyConfig"/>.
        /// </summary>
        public static PackOddsDisclosureData FromConfig(PackEconomyConfig config, string sourceLabel = "PackEconomyConfig")
        {
            PackEconomyConfig cfg = config ?? PackEconomyConfig.Baseline;
            return new PackOddsDisclosureData(
                sourceLabel,
                cfg.CardsPerPack,
                new SlotOddsPercentages(
                    cfg.GetSlot1To4WeightPerMille(Rarity.Common) / 10,
                    cfg.GetSlot1To4WeightPerMille(Rarity.Rare) / 10,
                    cfg.GetSlot1To4WeightPerMille(Rarity.Epic) / 10,
                    cfg.GetSlot1To4WeightPerMille(Rarity.Legendary) / 10),
                new SlotOddsPercentages(
                    cfg.GetSlot5WeightPerMille(Rarity.Common) / 10,
                    cfg.GetSlot5WeightPerMille(Rarity.Rare) / 10,
                    cfg.GetSlot5WeightPerMille(Rarity.Epic) / 10,
                    cfg.GetSlot5WeightPerMille(Rarity.Legendary) / 10),
                cfg.EpicPityThreshold,
                cfg.LegendaryPityThreshold,
                cfg.DuplicateProtection,
                cfg.GetDisenchantDust(Rarity.Common),
                cfg.GetDisenchantDust(Rarity.Rare),
                cfg.GetDisenchantDust(Rarity.Epic),
                cfg.GetDisenchantDust(Rarity.Legendary),
                cfg.GetCraftCost(Rarity.Common),
                cfg.GetCraftCost(Rarity.Rare),
                cfg.GetCraftCost(Rarity.Epic),
                cfg.GetCraftCost(Rarity.Legendary));
        }

        /// <summary>
        /// Parses drop rates and pity thresholds directly from the markdown contents of Docs/PACK_ECONOMY.md,
        /// falling back to <see cref="PackEconomyConfig.Baseline"/> for any unspecified fields.
        /// </summary>
        public static PackOddsDisclosureData ParseFromPackEconomyMarkdown(
            string markdownContent,
            PackEconomyConfig fallbackConfig = null)
        {
            PackEconomyConfig fallback = fallbackConfig ?? PackEconomyConfig.Baseline;
            if (string.IsNullOrWhiteSpace(markdownContent))
            {
                return FromConfig(fallback, "Fallback:" + fallback.ConfigName);
            }

            SlotOddsPercentages slots14 = new SlotOddsPercentages(
                fallback.GetSlot1To4WeightPerMille(Rarity.Common) / 10,
                fallback.GetSlot1To4WeightPerMille(Rarity.Rare) / 10,
                fallback.GetSlot1To4WeightPerMille(Rarity.Epic) / 10,
                fallback.GetSlot1To4WeightPerMille(Rarity.Legendary) / 10);

            Match m14 = Slot14Regex.Match(markdownContent);
            if (m14.Success)
            {
                slots14 = new SlotOddsPercentages(
                    ParseInt(m14.Groups[1].Value, slots14.CommonPercent),
                    ParseInt(m14.Groups[2].Value, slots14.RarePercent),
                    ParseInt(m14.Groups[3].Value, slots14.EpicPercent),
                    ParseInt(m14.Groups[4].Value, slots14.LegendaryPercent));
            }

            SlotOddsPercentages slot5 = new SlotOddsPercentages(
                0,
                fallback.GetSlot5WeightPerMille(Rarity.Rare) / 10,
                fallback.GetSlot5WeightPerMille(Rarity.Epic) / 10,
                fallback.GetSlot5WeightPerMille(Rarity.Legendary) / 10);

            Match m5 = Slot5Regex.Match(markdownContent);
            if (m5.Success)
            {
                slot5 = new SlotOddsPercentages(
                    0,
                    ParseInt(m5.Groups[1].Value, slot5.RarePercent),
                    ParseInt(m5.Groups[2].Value, slot5.EpicPercent),
                    ParseInt(m5.Groups[3].Value, slot5.LegendaryPercent));
            }

            int epicPity = fallback.EpicPityThreshold;
            Match mEpic = EpicPityRegex.Match(markdownContent);
            if (mEpic.Success)
            {
                epicPity = ParseInt(mEpic.Groups[1].Value, epicPity);
            }

            int legPity = fallback.LegendaryPityThreshold;
            Match mLeg = LegendaryPityRegex.Match(markdownContent);
            if (mLeg.Success)
            {
                legPity = ParseInt(mLeg.Groups[1].Value, legPity);
            }

            return new PackOddsDisclosureData(
                DefaultRelativeDocPath,
                fallback.CardsPerPack,
                slots14,
                slot5,
                epicPity,
                legPity,
                fallback.DuplicateProtection,
                fallback.GetDisenchantDust(Rarity.Common),
                fallback.GetDisenchantDust(Rarity.Rare),
                fallback.GetDisenchantDust(Rarity.Epic),
                fallback.GetDisenchantDust(Rarity.Legendary),
                fallback.GetCraftCost(Rarity.Common),
                fallback.GetCraftCost(Rarity.Rare),
                fallback.GetCraftCost(Rarity.Epic),
                fallback.GetCraftCost(Rarity.Legendary));
        }

        /// <summary>
        /// Loads and parses Docs/PACK_ECONOMY.md from disk (falling back to Baseline if file is absent on mobile builds).
        /// </summary>
        public static PackOddsDisclosureData LoadFromFileOrFallback(
            string absolutePath,
            PackEconomyConfig fallbackConfig = null)
        {
            if (!string.IsNullOrWhiteSpace(absolutePath) && File.Exists(absolutePath))
            {
                string markdown = File.ReadAllText(absolutePath, new UTF8Encoding(false));
                return ParseFromPackEconomyMarkdown(markdown, fallbackConfig);
            }

            return FromConfig(fallbackConfig ?? PackEconomyConfig.Baseline, "Fallback:Baseline");
        }

        /// <summary>
        /// Formats a player-facing randomized-item odds &amp; pity disclosure string compliant with
        /// Google Play Payments Policy and Steam store disclosure guidelines.
        /// </summary>
        public string FormatPlayerFacingDisclosure(
            int currentPacksSinceEpic,
            int currentPacksSinceLegendary,
            string aiArtDisclosureNote = null)
        {
            var sb = new StringBuilder(384);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "PACK ODDS DISCLOSURE ({0} Collectible Cards per Pack; No Tokens)\n",
                CardsPerPack);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "Slots 1-4 (each): {0}% Common | {1}% Rare | {2}% Epic | {3}% Legendary\n",
                Slots1To4.CommonPercent,
                Slots1To4.RarePercent,
                Slots1To4.EpicPercent,
                Slots1To4.LegendaryPercent);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "Slot 5 (Rare+): {0}% Rare | {1}% Epic | {2}% Legendary\n",
                Slot5RarePlus.RarePercent,
                Slot5RarePlus.EpicPercent,
                Slot5RarePlus.LegendaryPercent);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "Pity Guarantees (Shared Across All Channels): Epic at {0} packs ({1}/{0}), Legendary at {2} packs ({3}/{2}). Legendary takes precedence if both trigger.\n",
                EpicPityThreshold,
                currentPacksSinceEpic,
                LegendaryPityThreshold,
                currentPacksSinceLegendary);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "Duplicates (4th+ copies): Auto-disenchanted to Dust (C:{0} / R:{1} / E:{2} / L:{3}). Craft costs: C:{4} / R:{5} / E:{6} / L:{7}. Duplicate Protection: {8}.",
                DisenchantCommon,
                DisenchantRare,
                DisenchantEpic,
                DisenchantLegendary,
                CraftCommon,
                CraftRare,
                CraftEpic,
                CraftLegendary,
                DuplicateProtectionEnabled ? "ON" : "OFF");

            if (!string.IsNullOrWhiteSpace(aiArtDisclosureNote))
            {
                sb.Append('\n');
                sb.Append(aiArtDisclosureNote.Trim());
            }

            return sb.ToString();
        }

        private static int ParseInt(string raw, int fallback)
        {
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int val) ? val : fallback;
        }
    }
}
