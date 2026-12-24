using System;

namespace Aethercrown.Core.Cards
{
    /// <summary>
    /// Represents the five Sovereign Factions of Aethelgard plus the Neutral card pool.
    /// </summary>
    public enum Faction
    {
        /// <summary>Solara Dominion (prefix SOL).</summary>
        Solara = 0,

        /// <summary>Umbral Covenant (prefix UMB).</summary>
        Umbral = 1,

        /// <summary>Sylvan Conclave (prefix SYL).</summary>
        Sylvan = 2,

        /// <summary>Pyroclast Empire (prefix PYR).</summary>
        Pyroclast = 3,

        /// <summary>Astral Sanctum (prefix AST).</summary>
        Astral = 4,

        /// <summary>Neutral cross-faction card pool (prefix NEU).</summary>
        Neutral = 5
    }

    /// <summary>
    /// Domain rules for faction identifiers, main-faction eligibility, and sub-faction ownership.
    /// </summary>
    public static class FactionRules
    {
        /// <summary>
        /// Returns true if the faction is one of the five Sovereign Main Factions selectable for a deck.
        /// </summary>
        public static bool IsMainFaction(Faction faction)
        {
            return faction != Faction.Neutral;
        }

        /// <summary>
        /// Returns the 3-letter uppercase CardId prefix defined in GDD Section 7.3 for a faction.
        /// </summary>
        public static string GetCardIdPrefix(Faction faction)
        {
            switch (faction)
            {
                case Faction.Solara:
                    return "SOL";
                case Faction.Umbral:
                    return "UMB";
                case Faction.Sylvan:
                    return "SYL";
                case Faction.Pyroclast:
                    return "PYR";
                case Faction.Astral:
                    return "AST";
                case Faction.Neutral:
                    return "NEU";
                default:
                    throw new ArgumentOutOfRangeException(nameof(faction), faction, "Unknown faction.");
            }
        }

        /// <summary>
        /// Returns true if the given sub-faction archetype belongs to the specified faction or is Universal.
        /// </summary>
        public static bool IsSubFactionCompatible(Faction faction, SubFaction subFaction)
        {
            if (subFaction == SubFaction.Universal)
            {
                return true;
            }

            switch (faction)
            {
                case Faction.Solara:
                    return subFaction == SubFaction.DawnbladeVanguard
                        || subFaction == SubFaction.AegisCitadel
                        || subFaction == SubFaction.RadiantChoir;

                case Faction.Umbral:
                    return subFaction == SubFaction.OssuaryLegion
                        || subFaction == SubFaction.CrimsonCourt
                        || subFaction == SubFaction.GrimHarvest;

                case Faction.Sylvan:
                    return subFaction == SubFaction.FaeZephyr
                        || subFaction == SubFaction.GrovebornTitans
                        || subFaction == SubFaction.ThornweaverCircle;

                case Faction.Pyroclast:
                    return subFaction == SubFaction.CinderwingBrood
                        || subFaction == SubFaction.EmberforgeArsenal
                        || subFaction == SubFaction.ObsidianVanguard;

                case Faction.Astral:
                    return subFaction == SubFaction.StarweaverOrder
                        || subFaction == SubFaction.ClockworkFoundry
                        || subFaction == SubFaction.ChronoSpire;

                case Faction.Neutral:
                    return false;

                default:
                    throw new ArgumentOutOfRangeException(nameof(faction), faction, "Unknown faction.");
            }
        }
    }
}
