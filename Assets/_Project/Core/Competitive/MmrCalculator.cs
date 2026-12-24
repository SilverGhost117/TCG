using System;

namespace Aethercrown.Core.Competitive
{
    /// <summary>
    /// Deterministic integer-only Elo/MMR calculator (zero floating-point math per STUDIO_RULES.md).
    /// Uses a fixed permille (0..1000) logistic lookup table indexed by rating difference in 50-point steps
    /// with linear integer interpolation.
    /// </summary>
    public static class MmrCalculator
    {
        /// <summary>Default starting MMR for new Casual and Ranked accounts.</summary>
        public const int DefaultStartingMmr = 1200;

        /// <summary>Hard lower floor for player MMR.</summary>
        public const int MinMmr = 100;

        /// <summary>Default K-factor for standard matchmaking updates.</summary>
        public const int DefaultKFactor = 32;

        // Expected win probability in permille (0..1000) for positive rating differences 0, 50, 100, ..., 800.
        // Derived from 1000 / (1 + 10^(-diff / 400)), rounded to nearest integer.
        private static readonly int[] PositiveDiffExpectedPermille =
        {
            500, // diff = 0
            571, // diff = 50
            640, // diff = 100
            703, // diff = 150
            760, // diff = 200
            808, // diff = 250
            849, // diff = 300
            882, // diff = 350
            909, // diff = 400
            930, // diff = 450
            947, // diff = 500
            960, // diff = 550
            969, // diff = 600
            977, // diff = 650
            983, // diff = 700
            987, // diff = 750
            990  // diff = 800+
        };

        /// <summary>
        /// Computes expected score in permille (0..1000) for <paramref name="playerMmr"/> vs <paramref name="opponentMmr"/>.
        /// </summary>
        public static int ComputeExpectedPermille(int playerMmr, int opponentMmr)
        {
            int diff = playerMmr - opponentMmr;
            bool negative = diff < 0;
            int absDiff = negative ? -diff : diff;

            int expectedPos;
            if (absDiff >= 800)
            {
                expectedPos = PositiveDiffExpectedPermille[PositiveDiffExpectedPermille.Length - 1];
            }
            else
            {
                int bucket = absDiff / 50;
                int rem = absDiff % 50;
                int low = PositiveDiffExpectedPermille[bucket];
                int high = PositiveDiffExpectedPermille[bucket + 1];
                expectedPos = low + ((high - low) * rem) / 50;
            }

            return negative ? (1000 - expectedPos) : expectedPos;
        }

        /// <summary>
        /// Computes the signed integer MMR delta for a completed match.
        /// Guarantees at least +1 on Win and -1 on Loss unless clamped at <see cref="MinMmr"/>.
        /// </summary>
        public static int CalculateDelta(
            int playerMmr,
            int opponentMmr,
            PlayerMatchOutcome outcome,
            int kFactor = DefaultKFactor)
        {
            if (kFactor <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(kFactor), "KFactor must be positive.");
            }

            int actualPermille;
            switch (outcome)
            {
                case PlayerMatchOutcome.Win:
                    actualPermille = 1000;
                    break;
                case PlayerMatchOutcome.Draw:
                    actualPermille = 500;
                    break;
                case PlayerMatchOutcome.Loss:
                    actualPermille = 0;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown match outcome.");
            }

            int expectedPermille = ComputeExpectedPermille(playerMmr, opponentMmr);
            int numerator = kFactor * (actualPermille - expectedPermille);

            // Round half-away-from-zero in integer arithmetic.
            int delta = numerator >= 0
                ? (numerator + 500) / 1000
                : (numerator - 500) / 1000;

            if (outcome == PlayerMatchOutcome.Win && delta < 1)
            {
                delta = 1;
            }
            else if (outcome == PlayerMatchOutcome.Loss && delta > -1)
            {
                delta = -1;
            }

            return delta;
        }

        /// <summary>
        /// Applies <paramref name="delta"/> to <paramref name="currentMmr"/> clamped at <see cref="MinMmr"/>.
        /// </summary>
        public static int ApplyDelta(int currentMmr, int delta)
        {
            int next = currentMmr + delta;
            return next < MinMmr ? MinMmr : next;
        }
    }
}
