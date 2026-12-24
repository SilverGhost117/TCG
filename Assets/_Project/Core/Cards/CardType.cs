namespace Aethercrown.Core.Cards
{
    /// <summary>
    /// High-level card category defined in GDD Section 7.3.
    /// </summary>
    public enum CardType
    {
        /// <summary>Combatant occupying a board slot with Base and Evolved states.</summary>
        Unit = 0,

        /// <summary>Single-use effect that resolves immediately and moves to the Graveyard.</summary>
        Spell = 1,

        /// <summary>Persistent or Countdown board permanent that cannot attack or evolve.</summary>
        Relic = 2
    }
}
