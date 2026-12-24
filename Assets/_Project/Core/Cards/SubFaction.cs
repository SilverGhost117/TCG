namespace Aethercrown.Core.Cards
{
    /// <summary>
    /// Represents the 15 sub-faction archetypes across the five Sovereign Factions plus Universal.
    /// </summary>
    public enum SubFaction
    {
        /// <summary>Cross-archetype or Neutral card not tied to a single sub-faction.</summary>
        Universal = 0,

        // Solara Dominion (1A, 1B, 1C)
        /// <summary>Solara 1A: Aggro / Wide Tempo.</summary>
        DawnbladeVanguard = 1,

        /// <summary>Solara 1B: Midrange / Ward Control.</summary>
        AegisCitadel = 2,

        /// <summary>Solara 1C: Sustain / Heal Control.</summary>
        RadiantChoir = 3,

        // Umbral Covenant (2A, 2B, 2C)
        /// <summary>Umbral 2A: Deathrattle / Reanimate.</summary>
        OssuaryLegion = 4,

        /// <summary>Umbral 2B: Self-Damage / Drain Aggro.</summary>
        CrimsonCourt = 5,

        /// <summary>Umbral 2C: Sacrifice / Soul-Burn Control.</summary>
        GrimHarvest = 6,

        // Sylvan Conclave (3A, 3B, 3C)
        /// <summary>Sylvan 3A: Bounce / Combo Aggro.</summary>
        FaeZephyr = 7,

        /// <summary>Sylvan 3B: Ramp / Big Midrange.</summary>
        GrovebornTitans = 8,

        /// <summary>Sylvan 3C: Tempo-Lock / Poison Control.</summary>
        ThornweaverCircle = 9,

        // Pyroclast Empire (4A, 4B, 4C)
        /// <summary>Pyroclast 4A: Ramp / Dragon Finisher.</summary>
        CinderwingBrood = 10,

        /// <summary>Pyroclast 4B: Burn / Discard Aggro.</summary>
        EmberforgeArsenal = 11,

        /// <summary>Pyroclast 4C: Enrage / Self-Ping Midrange.</summary>
        ObsidianVanguard = 12,

        // Astral Sanctum (5A, 5B, 5C)
        /// <summary>Astral 5A: Spell-Slinger / Attune Combo.</summary>
        StarweaverOrder = 13,

        /// <summary>Astral 5B: Relic / Construct Midrange.</summary>
        ClockworkFoundry = 14,

        /// <summary>Astral 5C: Control / Inevitability.</summary>
        ChronoSpire = 15
    }
}
