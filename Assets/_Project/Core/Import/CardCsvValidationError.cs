using System;
using System.Globalization;

namespace Aethercrown.Core.Import
{
    /// <summary>
    /// Immutable structured validation error produced while importing a card CSV.
    /// </summary>
    public sealed class CardCsvValidationError
    {
        /// <summary>Gets the 1-based line number in the CSV file where the error occurred (0 if file-level).</summary>
        public int LineNumber { get; }

        /// <summary>Gets the CardId of the offending row, if available.</summary>
        public string CardId { get; }

        /// <summary>Gets the schema column name (or "Header" / "Row" / "File") associated with this error.</summary>
        public string ColumnName { get; }

        /// <summary>Gets the machine-readable error code.</summary>
        public CardCsvValidationErrorCode Code { get; }

        /// <summary>Gets the human-readable diagnostic message.</summary>
        public string Message { get; }

        /// <summary>
        /// Initializes a new <see cref="CardCsvValidationError"/>.
        /// </summary>
        public CardCsvValidationError(
            int lineNumber,
            string cardId,
            string columnName,
            CardCsvValidationErrorCode code,
            string message)
        {
            if (lineNumber < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(lineNumber), lineNumber, "LineNumber cannot be negative.");
            }

            LineNumber = lineNumber;
            CardId = cardId ?? string.Empty;
            ColumnName = string.IsNullOrEmpty(columnName) ? "Row" : columnName;
            Code = code;
            Message = message ?? string.Empty;
        }

        /// <inheritdoc />
        public override string ToString()
        {
            string idSegment = string.IsNullOrEmpty(CardId)
                ? string.Empty
                : string.Concat(" [", CardId, "]");

            return string.Format(
                CultureInfo.InvariantCulture,
                "Line {0}{1} ({2}) [{3}]: {4}",
                LineNumber,
                idSegment,
                ColumnName,
                Code,
                Message);
        }
    }
}
