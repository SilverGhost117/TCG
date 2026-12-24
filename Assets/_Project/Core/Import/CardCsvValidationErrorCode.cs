namespace Aethercrown.Core.Import
{
    /// <summary>
    /// Categorizes schema, syntax, and domain validation errors emitted by <see cref="CardCsvImporter"/>.
    /// </summary>
    public enum CardCsvValidationErrorCode
    {
        /// <summary>CSV input was null, empty, or contained no records.</summary>
        EmptyInput = 0,

        /// <summary>Input file did not exist at the requested path.</summary>
        FileNotFound = 1,

        /// <summary>RFC 4180 CSV syntax violation (e.g. unclosed quote or invalid quote placement).</summary>
        CsvSyntaxError = 2,

        /// <summary>Header row did not match the exact 20 columns of GDD Section 7.3.</summary>
        InvalidHeader = 3,

        /// <summary>Data row did not contain exactly 20 columns.</summary>
        InvalidColumnCount = 4,

        /// <summary>CardId column was empty or whitespace.</summary>
        MissingCardId = 5,

        /// <summary>CardId violated the required naming convention or faction/token prefix rules.</summary>
        InvalidCardIdFormat = 6,

        /// <summary>CardId appeared more than once in the CSV.</summary>
        DuplicateCardId = 7,

        /// <summary>CardName column was empty or whitespace.</summary>
        MissingCardName = 8,

        /// <summary>CardName exceeded the 28-character card frame limit.</summary>
        CardNameTooLong = 9,

        /// <summary>Enum column (Faction, SubFaction, CardType, Rarity) held an unrecognized value.</summary>
        InvalidEnum = 10,

        /// <summary>SubFaction did not belong to the card's declared Faction (and was not Universal).</summary>
        SubFactionMismatch = 11,

        /// <summary>IsToken column was not strictly TRUE or FALSE.</summary>
        InvalidBoolean = 12,

        /// <summary>Numeric column could not be parsed as an invariant 32-bit integer.</summary>
        InvalidInteger = 13,

        /// <summary>ManaCost was outside the legal 0..10 range.</summary>
        ManaCostOutOfRange = 14,

        /// <summary>Attack or Health value violated card-type constraints.</summary>
        InvalidStatValue = 15,

        /// <summary>Keyword entry was malformed, unknown, or illegal for the card type.</summary>
        InvalidKeyword = 16,

        /// <summary>Same keyword appeared more than once within the same keyword list.</summary>
        DuplicateKeyword = 17,

        /// <summary>Pipe-delimited effect script list contained an empty clause.</summary>
        InvalidEffectScript = 18,

        /// <summary>Non-Unit card (Spell or Relic) populated Evolved state fields.</summary>
        NonUnitHasEvolvedData = 19,

        /// <summary>ArtAssetPath column was empty or whitespace.</summary>
        MissingArtAssetPath = 20
    }
}
