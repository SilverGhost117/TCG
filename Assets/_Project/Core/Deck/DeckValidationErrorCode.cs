namespace Aethercrown.Core.Deck
{
    /// <summary>
    /// Categorizes deck construction rule violations defined in GDD Section 2.1.
    /// </summary>
    public enum DeckValidationErrorCode
    {
        /// <summary>Chosen main faction is Neutral or undefined instead of one of the 5 Sovereign Factions.</summary>
        InvalidMainFaction = 0,

        /// <summary>Deck does not contain exactly 40 cards.</summary>
        InvalidDeckSize = 1,

        /// <summary>Deck references a CardId that does not exist in the CardDatabase.</summary>
        UnknownCardId = 2,

        /// <summary>Deck includes an uncollectible token card (IsToken == true).</summary>
        TokenNotAllowedInDeck = 3,

        /// <summary>Deck includes a card belonging to a faction other than the chosen Main Faction or Neutral.</summary>
        IllegalFaction = 4,

        /// <summary>Deck contains more than 3 copies of a unique CardId.</summary>
        CopyLimitExceeded = 5,

        /// <summary>Deck includes a card outside the active seasonal set-rotation allowlist or on the banlist.</summary>
        CardNotInAllowedSet = 6
    }
}
