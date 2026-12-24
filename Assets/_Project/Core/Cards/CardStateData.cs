using System;
using System.Collections.Generic;

namespace Aethercrown.Core.Cards
{
    /// <summary>
    /// Immutable snapshot of a card's stats, keywords, effect scripts, and rules text for either its Base or Evolved state.
    /// </summary>
    public sealed class CardStateData
    {
        /// <summary>Reusable empty state (used for EvolvedState of non-Unit cards such as Spells and Relics).</summary>
        public static readonly CardStateData Empty = new CardStateData(
            0,
            0,
            Array.Empty<KeywordEntry>(),
            Array.Empty<string>(),
            string.Empty);

        private readonly KeywordEntry[] _keywords;
        private readonly string[] _effectScripts;

        /// <summary>Gets the printed Attack value in this state (0 for Spells and Relics).</summary>
        public int Attack { get; }

        /// <summary>Gets the printed Health value in this state (or Countdown value for Base state of a Relic; 0 for Spells).</summary>
        public int Health { get; }

        /// <summary>Gets the immutable list of keywords active in this state.</summary>
        public IReadOnlyList<KeywordEntry> Keywords { get; }

        /// <summary>Gets the immutable list of pipe-delimited DSL effect script clauses active in this state.</summary>
        public IReadOnlyList<string> EffectScripts { get; }

        /// <summary>Gets the player-facing rules text for this state.</summary>
        public string CardText { get; }

        /// <summary>
        /// Initializes a new immutable <see cref="CardStateData"/> instance.
        /// </summary>
        public CardStateData(
            int attack,
            int health,
            IEnumerable<KeywordEntry> keywords,
            IEnumerable<string> effectScripts,
            string cardText)
        {
            if (attack < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(attack), attack, "Attack cannot be negative.");
            }

            if (health < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(health), health, "Health cannot be negative.");
            }

            Attack = attack;
            Health = health;
            _keywords = CopyToArray(keywords);
            _effectScripts = CopyStringsToArray(effectScripts);
            Keywords = Array.AsReadOnly(_keywords);
            EffectScripts = Array.AsReadOnly(_effectScripts);
            CardText = cardText ?? string.Empty;
        }

        /// <summary>
        /// Returns true if this state includes the specified keyword.
        /// </summary>
        public bool HasKeyword(CardKeyword keyword)
        {
            for (int i = 0; i < _keywords.Length; i++)
            {
                if (_keywords[i].Keyword == keyword)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Attempts to retrieve the numeric parameter attached to a parameterized keyword in this state.
        /// </summary>
        public bool TryGetKeywordParameter(CardKeyword keyword, out int parameter)
        {
            for (int i = 0; i < _keywords.Length; i++)
            {
                if (_keywords[i].Keyword == keyword && _keywords[i].Parameter.HasValue)
                {
                    parameter = _keywords[i].Parameter.Value;
                    return true;
                }
            }

            parameter = 0;
            return false;
        }

        private static KeywordEntry[] CopyToArray(IEnumerable<KeywordEntry> source)
        {
            if (source == null)
            {
                return Array.Empty<KeywordEntry>();
            }

            var list = new List<KeywordEntry>();
            foreach (KeywordEntry item in source)
            {
                list.Add(item);
            }

            return list.Count == 0 ? Array.Empty<KeywordEntry>() : list.ToArray();
        }

        private static string[] CopyStringsToArray(IEnumerable<string> source)
        {
            if (source == null)
            {
                return Array.Empty<string>();
            }

            var list = new List<string>();
            foreach (string item in source)
            {
                if (item == null)
                {
                    throw new ArgumentException("Effect script collection cannot contain null elements.", nameof(source));
                }

                list.Add(item);
            }

            return list.Count == 0 ? Array.Empty<string>() : list.ToArray();
        }
    }
}
