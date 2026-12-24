using System;
using System.Globalization;

namespace Aethercrown.Core.Cards
{
    /// <summary>
    /// Immutable keyword entry supporting both plain keywords (e.g. "Ward") and parameterized keywords (e.g. "Rally 7", "Countdown 3").
    /// </summary>
    public readonly struct KeywordEntry : IEquatable<KeywordEntry>
    {
        /// <summary>Gets the keyword identifier.</summary>
        public CardKeyword Keyword { get; }

        /// <summary>Gets the optional positive integer parameter for parameterized keywords.</summary>
        public int? Parameter { get; }

        /// <summary>Gets whether this keyword carries an explicit numeric parameter.</summary>
        public bool HasParameter => Parameter.HasValue;

        /// <summary>
        /// Initializes a new <see cref="KeywordEntry"/>.
        /// </summary>
        public KeywordEntry(CardKeyword keyword, int? parameter = null)
        {
            if (!Enum.IsDefined(typeof(CardKeyword), keyword))
            {
                throw new ArgumentOutOfRangeException(nameof(keyword), keyword, "Undefined CardKeyword value.");
            }

            if (parameter.HasValue)
            {
                if (!SupportsParameter(keyword))
                {
                    throw new ArgumentException(
                        string.Format(CultureInfo.InvariantCulture, "Keyword '{0}' does not accept a numeric parameter.", keyword),
                        nameof(parameter));
                }

                if (parameter.Value <= 0)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(parameter),
                        parameter.Value,
                        "Keyword parameter must be a positive integer.");
                }
            }

            Keyword = keyword;
            Parameter = parameter;
        }

        /// <summary>
        /// Returns true if the given keyword supports an integer parameter (Countdown X, Rally X, Soulcraft X, Flourish X).
        /// </summary>
        public static bool SupportsParameter(CardKeyword keyword)
        {
            return keyword == CardKeyword.Countdown
                || keyword == CardKeyword.Rally
                || keyword == CardKeyword.Soulcraft
                || keyword == CardKeyword.Flourish;
        }

        /// <summary>
        /// Attempts to parse a single keyword token (e.g. "Ward", "Countdown 3", "Rally 10").
        /// </summary>
        public static bool TryParse(string raw, out KeywordEntry entry, out string errorMessage)
        {
            entry = default;
            errorMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(raw))
            {
                errorMessage = "Keyword token cannot be empty.";
                return false;
            }

            string trimmed = raw.Trim();
            string[] parts = trimmed.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || parts.Length > 2)
            {
                errorMessage = string.Format(CultureInfo.InvariantCulture, "Malformed keyword token '{0}'.", trimmed);
                return false;
            }

            string nameToken = parts[0];
            if (char.IsDigit(nameToken[0]) || nameToken[0] == '-' || nameToken[0] == '+'
                || !Enum.TryParse(nameToken, false, out CardKeyword keyword)
                || !Enum.IsDefined(typeof(CardKeyword), keyword))
            {
                errorMessage = string.Format(CultureInfo.InvariantCulture, "Unknown keyword '{0}'.", nameToken);
                return false;
            }

            if (parts.Length == 1)
            {
                entry = new KeywordEntry(keyword, null);
                return true;
            }

            if (!SupportsParameter(keyword))
            {
                errorMessage = string.Format(
                    CultureInfo.InvariantCulture,
                    "Keyword '{0}' does not accept a numeric parameter ('{1}').",
                    keyword,
                    trimmed);
                return false;
            }

            if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int paramValue)
                || paramValue <= 0)
            {
                errorMessage = string.Format(
                    CultureInfo.InvariantCulture,
                    "Keyword '{0}' requires a positive integer parameter, got '{1}'.",
                    keyword,
                    parts[1]);
                return false;
            }

            entry = new KeywordEntry(keyword, paramValue);
            return true;
        }

        /// <inheritdoc />
        public bool Equals(KeywordEntry other)
        {
            return Keyword == other.Keyword && Parameter == other.Parameter;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is KeywordEntry other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            unchecked
            {
                return ((int)Keyword * 397) ^ (Parameter ?? -1);
            }
        }

        /// <summary>Equality operator.</summary>
        public static bool operator ==(KeywordEntry left, KeywordEntry right) => left.Equals(right);

        /// <summary>Inequality operator.</summary>
        public static bool operator !=(KeywordEntry left, KeywordEntry right) => !left.Equals(right);

        /// <inheritdoc />
        public override string ToString()
        {
            return Parameter.HasValue
                ? string.Format(CultureInfo.InvariantCulture, "{0} {1}", Keyword, Parameter.Value)
                : Keyword.ToString();
        }
    }
}
