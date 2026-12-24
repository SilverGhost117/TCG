using System;
using System.Collections.Generic;

namespace Aethercrown.Core.Import
{
    /// <summary>
    /// Authoritative 20-column schema constants for Docs/CARD_DATABASE.csv (GDD Section 7.3).
    /// </summary>
    public static class CardCsvSchema
    {
        /// <summary>Default repository-relative path to the master card CSV.</summary>
        public const string DefaultRelativeCsvPath = "Docs/CARD_DATABASE.csv";

        /// <summary>Exact number of columns mandated by GDD Section 7.3.</summary>
        public const int ExpectedColumnCount = 20;

        /// <summary>Minimum allowed printed ManaCost.</summary>
        public const int MinManaCost = 0;

        /// <summary>Maximum allowed printed ManaCost.</summary>
        public const int MaxManaCost = 10;

        /// <summary>Maximum CardName character length for card frame legibility.</summary>
        public const int MaxCardNameLength = 28;

        /// <summary>Delimiter separating multi-value entries in keyword and effect script columns.</summary>
        public const char MultiValueDelimiter = '|';

        /// <summary>Exact 20 column indices in schema order.</summary>
        public const int ColCardId = 0;
        public const int ColCardName = 1;
        public const int ColFaction = 2;
        public const int ColSubFaction = 3;
        public const int ColCardType = 4;
        public const int ColRarity = 5;
        public const int ColIsToken = 6;
        public const int ColManaCost = 7;
        public const int ColBaseAttack = 8;
        public const int ColBaseHealth = 9;
        public const int ColBaseKeywords = 10;
        public const int ColBaseEffectScript = 11;
        public const int ColBaseCardText = 12;
        public const int ColEvoAttack = 13;
        public const int ColEvoHealth = 14;
        public const int ColEvoKeywords = 15;
        public const int ColEvoEffectScript = 16;
        public const int ColEvoCardText = 17;
        public const int ColArtPromptTag = 18;
        public const int ColArtAssetPath = 19;

        private static readonly string[] ExpectedHeadersArray =
        {
            "CardId",
            "CardName",
            "Faction",
            "SubFaction",
            "CardType",
            "Rarity",
            "IsToken",
            "ManaCost",
            "BaseAttack",
            "BaseHealth",
            "BaseKeywords",
            "BaseEffectScript",
            "BaseCardText",
            "EvoAttack",
            "EvoHealth",
            "EvoKeywords",
            "EvoEffectScript",
            "EvoCardText",
            "ArtPromptTag",
            "ArtAssetPath"
        };

        /// <summary>
        /// Gets the exact 20 expected CSV column headers in order.
        /// </summary>
        public static IReadOnlyList<string> ExpectedHeaders { get; } = Array.AsReadOnly(ExpectedHeadersArray);
    }
}
