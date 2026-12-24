using System;
using System.Collections.Generic;

namespace Aethercrown.Core.Deck
{
    /// <summary>
    /// Immutable outcome of validating a deck via <see cref="DeckValidator"/>.
    /// </summary>
    public sealed class DeckValidationResult
    {
        private readonly DeckValidationError[] _errors;

        /// <summary>Gets whether the deck satisfies all GDD Section 2.1 deck construction rules.</summary>
        public bool IsValid => _errors.Length == 0;

        /// <summary>Gets all deck construction violations discovered during validation.</summary>
        public IReadOnlyList<DeckValidationError> Errors { get; }

        /// <summary>
        /// Initializes a new <see cref="DeckValidationResult"/>.
        /// </summary>
        public DeckValidationResult(IReadOnlyList<DeckValidationError> errors)
        {
            if (errors == null || errors.Count == 0)
            {
                _errors = Array.Empty<DeckValidationError>();
            }
            else
            {
                _errors = new DeckValidationError[errors.Count];
                for (int i = 0; i < errors.Count; i++)
                {
                    _errors[i] = errors[i];
                }
            }

            Errors = Array.AsReadOnly(_errors);
        }
    }
}
