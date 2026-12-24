using System;

namespace Aethercrown.Core.Random
{
    /// <summary>
    /// Cross-platform deterministic Xoshiro256** PRNG seeded via SplitMix64.
    /// Produces bit-for-bit identical sequences across .NET, Mono, and IL2CPP runtimes.
    /// </summary>
    public sealed class Xoshiro256StarStarRandom : IRandomProvider
    {
        private ulong _s0;
        private ulong _s1;
        private ulong _s2;
        private ulong _s3;

        /// <summary>
        /// Initializes a new <see cref="Xoshiro256StarStarRandom"/> seeded via SplitMix64 from an unsigned 64-bit seed.
        /// </summary>
        public Xoshiro256StarStarRandom(ulong seed)
        {
            ulong state = seed;
            _s0 = SplitMix64Next(ref state);
            _s1 = SplitMix64Next(ref state);
            _s2 = SplitMix64Next(ref state);
            _s3 = SplitMix64Next(ref state);

            // Guard against the all-zero absorbing state.
            if ((_s0 | _s1 | _s2 | _s3) == 0UL)
            {
                _s0 = 0x9E3779B97F4A7C15UL;
            }
        }

        /// <summary>
        /// Initializes a new <see cref="Xoshiro256StarStarRandom"/> seeded from a 32-bit integer seed.
        /// </summary>
        public Xoshiro256StarStarRandom(int seed)
            : this(unchecked((ulong)(long)seed))
        {
        }

        private Xoshiro256StarStarRandom(ulong s0, ulong s1, ulong s2, ulong s3)
        {
            _s0 = s0;
            _s1 = s1;
            _s2 = s2;
            _s3 = s3;
        }

        /// <summary>
        /// Restores an instance from explicitly serialized 256-bit internal state words.
        /// </summary>
        public static Xoshiro256StarStarRandom FromState(ulong s0, ulong s1, ulong s2, ulong s3)
        {
            if ((s0 | s1 | s2 | s3) == 0UL)
            {
                throw new ArgumentException("Xoshiro256** state cannot be all zeros.");
            }

            return new Xoshiro256StarStarRandom(s0, s1, s2, s3);
        }

        /// <summary>
        /// Exports the 256-bit internal state words for replay or network serialization.
        /// </summary>
        public void GetState(out ulong s0, out ulong s1, out ulong s2, out ulong s3)
        {
            s0 = _s0;
            s1 = _s1;
            s2 = _s2;
            s3 = _s3;
        }

        /// <inheritdoc />
        public ulong NextUInt64()
        {
            ulong result = RotateLeft(_s1 * 5UL, 7) * 9UL;
            ulong t = _s1 << 17;

            _s2 ^= _s0;
            _s3 ^= _s1;
            _s1 ^= _s2;
            _s0 ^= _s3;

            _s2 ^= t;
            _s3 = RotateLeft(_s3, 45);

            return result;
        }

        /// <inheritdoc />
        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxExclusive),
                    "maxExclusive must be strictly greater than minInclusive.");
            }

            ulong range = (ulong)((long)maxExclusive - (long)minInclusive);
            if (range == 1UL)
            {
                return minInclusive;
            }

            // Unbiased rejection sampling (no floating-point math, zero modulo bias).
            ulong threshold = unchecked(0UL - range) % range;
            ulong sample;
            do
            {
                sample = NextUInt64();
            }
            while (sample < threshold);

            long offset = (long)(sample % range);
            return (int)((long)minInclusive + offset);
        }

        /// <inheritdoc />
        public IRandomProvider Clone()
        {
            return new Xoshiro256StarStarRandom(_s0, _s1, _s2, _s3);
        }

        private static ulong SplitMix64Next(ref ulong state)
        {
            ulong z = state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        private static ulong RotateLeft(ulong value, int shift)
        {
            return (value << shift) | (value >> (64 - shift));
        }
    }
}
