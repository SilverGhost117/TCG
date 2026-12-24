namespace Aethercrown.Core.Rules
{
    /// <summary>
    /// Optional clause condition prefixes supported by the card effect DSL.
    /// </summary>
    public enum EffectConditionType
    {
        /// <summary>Unconditional clause.</summary>
        None = 0,

        /// <summary>True when owner.TotalUnitsSummoned &gt;= Parameter.</summary>
        IfRally = 1,

        /// <summary>True when priorCardsPlayedThisTurn &gt;= Parameter.</summary>
        IfFlourish = 2,

        /// <summary>True when owner.MaxMana &gt;= 7.</summary>
        IfApex = 3
    }

    /// <summary>
    /// All 24 DSL commands authored across Docs/CARD_DATABASE.csv.
    /// </summary>
    public enum EffectCommandType
    {
        AddSoul = 0,
        AttuneCharge = 1,
        BounceAlly = 2,
        BounceEnemy = 3,
        BuffAllAllies = 4,
        BuffAlly = 5,
        BuffSelf = 6,
        DamageAllEnemyUnits = 7,
        DamageLeader = 8,
        DamageOwnLeader = 9,
        DamageSelf = 10,
        DamageUnit = 11,
        DestroyRelic = 12,
        DestroyUnit = 13,
        Discard = 14,
        Draw = 15,
        EvolveAlly = 16,
        GainEP = 17,
        GainMana = 18,
        HealLeader = 19,
        HealUnit = 20,
        RampMana = 21,
        SpendSoul = 22,
        Summon = 23
    }
}
