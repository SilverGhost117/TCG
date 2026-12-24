using System;
using Aethercrown.Core.Cards;
using UnityEngine;

namespace Aethercrown.Unity.Cards
{
    /// <summary>
    /// Unity-serializable mirror of <see cref="KeywordEntry"/> for Inspector preview.
    /// Uses an explicit boolean flag because Unity serialization does not support nullable value types.
    /// </summary>
    [Serializable]
    public struct SerializableKeywordEntry
    {
        [SerializeField] private CardKeyword _keyword;
        [SerializeField] private bool _hasParameter;
        [SerializeField] private int _parameter;

        /// <summary>Gets the keyword identifier.</summary>
        public CardKeyword Keyword => _keyword;

        /// <summary>Gets whether this entry has a numeric parameter.</summary>
        public bool HasParameter => _hasParameter;

        /// <summary>Gets the numeric parameter value (valid when <see cref="HasParameter"/> is true).</summary>
        public int Parameter => _parameter;

        /// <summary>
        /// Creates a Unity-serializable entry from an immutable Core <see cref="KeywordEntry"/>.
        /// </summary>
        public static SerializableKeywordEntry FromCore(KeywordEntry entry)
        {
            return new SerializableKeywordEntry
            {
                _keyword = entry.Keyword,
                _hasParameter = entry.HasParameter,
                _parameter = entry.Parameter ?? 0
            };
        }

        /// <summary>
        /// Converts this serialized entry back into an immutable Core <see cref="KeywordEntry"/>.
        /// </summary>
        public KeywordEntry ToCore()
        {
            return _hasParameter
                ? new KeywordEntry(_keyword, _parameter)
                : new KeywordEntry(_keyword, null);
        }
    }
}
