namespace Aethercrown.Core.Rules
{
    /// <summary>
    /// Standard trigger hooks defined in GDD Sections 4.4 and 5.2.
    /// </summary>
    public enum TriggerType
    {
        /// <summary>Fires only when played from Hand.</summary>
        OnPlay = 0,

        /// <summary>Fires whenever entering the Board from Hand or an effect.</summary>
        OnSummon = 1,

        /// <summary>Fires on the evolving Unit itself when it Evolves.</summary>
        OnEvolve = 2,

        /// <summary>Fires on allied board permanents when another allied Unit Evolves.</summary>
        OnAllyEvolve = 3,

        /// <summary>Fires on opposing board permanents when an enemy Unit Evolves.</summary>
        OnEnemyEvolve = 4,

        /// <summary>Fires when this Unit declares an attack.</summary>
        OnAttack = 5,

        /// <summary>Fires when this Unit takes damage.</summary>
        OnDamage = 6,

        /// <summary>Fires when this Unit or Relic is destroyed and enters the Graveyard.</summary>
        OnDeath = 7,

        /// <summary>Fires during active player's TurnStartPhase on surviving permanents.</summary>
        OnTurnStart = 8,

        /// <summary>Fires during active player's TurnEndPhase.</summary>
        OnTurnEnd = 9,

        /// <summary>Fires when the owner casts a Spell.</summary>
        OnSpellCast = 10
    }
}
