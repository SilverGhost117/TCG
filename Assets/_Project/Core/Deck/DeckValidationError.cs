using System.Globalization;

namespace Aethercrown.Core.Deck
{
    /// <summary>
    /// Immutable structured error describing a deck legality violation.
    /// </summary>
    public sealed class DeckValidationError
    {
        /// <summary>Gets the machine-readable error code.</summary>
        public DeckValidationErrorCode Code { get; }

        /// <summary>Gets the offending CardId, if applicable.</summary>
        public string CardId { get; }

        /// <summary>Gets the human-readable error description.</summary>
        public string Message { get; }

        /// <summary>
        /// Initializes a new <see cref="DeckValidationError"/>.
        /// </summary>
        public DeckValidationError(DeckValidationErrorCode code, string cardId, string message)
        {
            Code = code;
            CardId = cardId ?? string.Empty;
            Message = message ?? string.Empty;
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return string.IsNullOrEmpty(CardId)
                ? string.Format(CultureInfo.InvariantCulture, "[{0}] {1}", Code, Message)
                : string.Format(CultureInfo.InvariantCulture, "[{0}] ({1}) {2}", Code, CardId, Message);
        }
    }
}
