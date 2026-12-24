namespace Aethercrown.Core.Deck
{
    /// <summary>
    /// Deck construction rule constants defined in GDD Section 2.1.
    /// </summary>
    public static class DeckRules
    {
        /// <summary>Exact required number of cards in a legal deck.</summary>
        public const int RequiredDeckSize = 40;

        /// <summary>Maximum allowed copies of any unique CardId (applies uniformly across all rarities).</summary>
        public const int MaxCopiesPerCard = 3;
    }
}
