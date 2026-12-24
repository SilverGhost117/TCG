namespace Aethercrown.Core.Simulation
{
    /// <summary>
    /// Represents the five match zones defined in GDD Section 2.3.
    /// </summary>
    public enum CardZone
    {
        /// <summary>Ordered draw stack (index 0 is top of deck).</summary>
        Deck = 0,

        /// <summary>Player's hand (hard cap 9 cards; overflow burns to Graveyard).</summary>
        Hand = 1,

        /// <summary>Battlefield (fixed 5 slots: 0..4).</summary>
        Board = 2,

        /// <summary>Crypt / discard pile (unlimited; increments SoulCount).</summary>
        Graveyard = 3,

        /// <summary>Void / removed from play (does not trigger OnDeath or SoulCount).</summary>
        Banished = 4
    }
}
