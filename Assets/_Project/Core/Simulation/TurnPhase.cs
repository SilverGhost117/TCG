namespace Aethercrown.Core.Simulation
{
    /// <summary>
    /// Sequential turn phases defined in GDD Sections 2.4 and 2.5.
    /// </summary>
    public enum TurnPhase
    {
        /// <summary>Pre-game simultaneous opening hand mulligan step.</summary>
        Mulligan = 0,

        /// <summary>Turn start: increment TurnNumber, reset flags, tick Relic Countdowns, resolve OnTurnStart.</summary>
        TurnStart = 1,

        /// <summary>Increase MaxMana by +1 (cap 10) and refill CurrentMana = MaxMana.</summary>
        Mana = 2,

        /// <summary>Draw 1 card (2 cards for Player 2 on Turn 1); evaluate Empty Deck Loss and Hand Burn.</summary>
        Draw = 3,

        /// <summary>Interactive phase for PlayCard, EvolveUnit, DeclareAttack, EndTurn, and Concede.</summary>
        Main = 4,

        /// <summary>Resolve OnTurnEnd triggers, expire end-of-turn modifiers, clear unspent Mana, transition turn.</summary>
        TurnEnd = 5,

        /// <summary>Terminal state once a winner or draw has been decided.</summary>
        MatchOver = 6
    }
}
