using System;
using System.Collections.Generic;
using Aethercrown.Core.Cards;

namespace Aethercrown.Core.Import
{
    /// <summary>
    /// Immutable outcome of importing a card CSV via <see cref="CardCsvImporter"/>.
    /// </summary>
    public sealed class CardCsvImportResult
    {
        private readonly CardData[] _cards;
        private readonly CardCsvValidationError[] _errors;

        /// <summary>Gets whether import succeeded with zero validation or syntax errors.</summary>
        public bool IsSuccess => _errors.Length == 0;

        /// <summary>Gets all valid <see cref="CardData"/> records imported from the CSV.</summary>
        public IReadOnlyList<CardData> Cards { get; }

        /// <summary>Gets all validation and syntax errors encountered during import.</summary>
        public IReadOnlyList<CardCsvValidationError> Errors { get; }

        /// <summary>
        /// Initializes a new <see cref="CardCsvImportResult"/>.
        /// </summary>
        public CardCsvImportResult(
            IReadOnlyList<CardData> cards,
            IReadOnlyList<CardCsvValidationError> errors)
        {
            _cards = CopyArray(cards);
            _errors = CopyArray(errors);
            Cards = Array.AsReadOnly(_cards);
            Errors = Array.AsReadOnly(_errors);
        }

        /// <summary>
        /// Builds an immutable <see cref="CardDatabase"/> from imported cards.
        /// Throws <see cref="InvalidOperationException"/> if <see cref="IsSuccess"/> is false.
        /// </summary>
        public CardDatabase BuildDatabase()
        {
            if (!IsSuccess)
            {
                throw new InvalidOperationException(
                    "Cannot build CardDatabase from a failed CSV import result. Inspect Errors first.");
            }

            return new CardDatabase(_cards);
        }

        private static T[] CopyArray<T>(IReadOnlyList<T> source)
        {
            if (source == null || source.Count == 0)
            {
                return Array.Empty<T>();
            }

            var copy = new T[source.Count];
            for (int i = 0; i < source.Count; i++)
            {
                copy[i] = source[i];
            }

            return copy;
        }
    }
}
