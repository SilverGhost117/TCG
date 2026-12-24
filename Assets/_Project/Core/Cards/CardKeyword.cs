namespace Aethercrown.Core.Cards
{
    /// <summary>
    /// Universal combat/persistent keywords (GDD Section 5.1) and faction signature keywords (GDD Section 6).
    /// </summary>
    public enum CardKeyword
    {
        /// <summary>Enemy units must attack a unit with Ward before non-Ward units or the Leader.</summary>
        Ward = 0,

        /// <summary>May attack enemy Units on the turn it enters play.</summary>
        Rush = 1,

        /// <summary>May attack enemy Units or the enemy Leader on the turn it enters play.</summary>
        Haste = 2,

        /// <summary>Negates the next single instance of damage (&gt; 0) dealt to this unit, then removes Barrier.</summary>
        Barrier = 3,

        /// <summary>Any unit dealt combat or effect damage (&gt; 0) by this unit is immediately destroyed.</summary>
        Bane = 4,

        /// <summary>Whenever this unit deals damage during your turn, heal your Leader for that exact amount.</summary>
        Drain = 5,

        /// <summary>Cannot be targeted by attacks or enemy spells/abilities until it attacks or deals damage.</summary>
        Stealth = 6,

        /// <summary>Relics only: loses 1 Countdown each TurnStartPhase and triggers OnDeath at 0.</summary>
        Countdown = 7,

        /// <summary>Solara signature keyword: activates enhanced effects at TotalUnitsSummoned &gt;= X.</summary>
        Rally = 8,

        /// <summary>Umbral signature keyword: spends X from SoulCount for an enhanced effect.</summary>
        Soulcraft = 9,

        /// <summary>Sylvan signature keyword: triggers bonus effects at CardsPlayedThisTurn &gt;= X.</summary>
        Flourish = 10,

        /// <summary>Pyroclast signature keyword: activates enhanced effects whenever MaxMana &gt;= 7.</summary>
        Apex = 11,

        /// <summary>Astral signature keyword: gains +1 Attune Charge in hand whenever you cast a Spell.</summary>
        Attune = 12
    }
}
