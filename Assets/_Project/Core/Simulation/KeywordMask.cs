using System;
using System.Collections.Generic;
using Aethercrown.Core.Cards;

namespace Aethercrown.Core.Simulation
{
    /// <summary>
    /// Allocation-free bitmask representing active <see cref="CardKeyword"/> flags on a live <see cref="CardInstance"/>.
    /// </summary>
    [Flags]
    public enum KeywordMask : uint
    {
        /// <summary>No keywords active.</summary>
        None = 0u,

        /// <summary>Ward combat keyword.</summary>
        Ward = 1u << 0,

        /// <summary>Rush combat keyword.</summary>
        Rush = 1u << 1,

        /// <summary>Haste combat keyword.</summary>
        Haste = 1u << 2,

        /// <summary>Barrier damage-negation keyword.</summary>
        Barrier = 1u << 3,

        /// <summary>Bane lethal-damage keyword.</summary>
        Bane = 1u << 4,

        /// <summary>Drain leader-heal keyword.</summary>
        Drain = 1u << 5,

        /// <summary>Stealth untargetable keyword.</summary>
        Stealth = 1u << 6,

        /// <summary>Countdown relic keyword.</summary>
        Countdown = 1u << 7,

        /// <summary>Rally faction keyword.</summary>
        Rally = 1u << 8,

        /// <summary>Soulcraft faction keyword.</summary>
        Soulcraft = 1u << 9,

        /// <summary>Flourish faction keyword.</summary>
        Flourish = 1u << 10,

        /// <summary>Apex faction keyword.</summary>
        Apex = 1u << 11,

        /// <summary>Attune faction keyword.</summary>
        Attune = 1u << 12
    }

    /// <summary>
    /// Helper utilities converting between <see cref="CardKeyword"/> and <see cref="KeywordMask"/> with zero allocations.
    /// </summary>
    public static class KeywordMaskHelper
    {
        /// <summary>
        /// Converts a single <see cref="CardKeyword"/> enum value to its corresponding <see cref="KeywordMask"/> bit.
        /// </summary>
        public static KeywordMask FromKeyword(CardKeyword keyword)
        {
            return (KeywordMask)(1u << (int)keyword);
        }

        /// <summary>
        /// Builds a <see cref="KeywordMask"/> from a read-only list of <see cref="KeywordEntry"/> values.
        /// </summary>
        public static KeywordMask FromKeywordList(IReadOnlyList<KeywordEntry> keywords)
        {
            KeywordMask mask = KeywordMask.None;
            if (keywords == null)
            {
                return mask;
            }

            for (int i = 0; i < keywords.Count; i++)
            {
                mask |= FromKeyword(keywords[i].Keyword);
            }

            return mask;
        }

        /// <summary>
        /// Returns true if all bits of <paramref name="flag"/> are set in <paramref name="mask"/>.
        /// </summary>
        public static bool Has(KeywordMask mask, KeywordMask flag)
        {
            return (mask & flag) == flag;
        }

        /// <summary>
        /// Returns true if <paramref name="keyword"/> is set in <paramref name="mask"/>.
        /// </summary>
        public static bool Has(KeywordMask mask, CardKeyword keyword)
        {
            KeywordMask bit = FromKeyword(keyword);
            return (mask & bit) == bit;
        }
    }
}
