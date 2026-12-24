using System;
using System.Collections.Generic;

namespace Aethercrown.Core.Random
{
    /// <summary>
    /// Deterministic Fisher-Yates shuffle utility required by STUDIO_RULES.md Section 3.3.
    /// </summary>
    public static class DeterministicShuffle
    {
        /// <summary>
        /// Shuffles <paramref name="list"/> in place using Fisher-Yates (descending index from Count - 1 down to 1).
        /// </summary>
        public static void Shuffle<T>(IList<T> list, IRandomProvider rng)
        {
            if (list == null)
            {
                throw new ArgumentNullException(nameof(list));
            }

            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            for (int i = list.Count - 1; i >= 1; i--)
            {
                int j = rng.NextInt(0, i + 1);
                if (i != j)
                {
                    T temp = list[i];
                    list[i] = list[j];
                    list[j] = temp;
                }
            }
        }
    }
}
