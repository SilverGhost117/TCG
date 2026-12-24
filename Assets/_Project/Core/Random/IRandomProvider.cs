namespace Aethercrown.Core.Random
{
    /// <summary>
    /// Deterministic, cloneable random number provider contract required by STUDIO_RULES.md.
    /// All stochastic match mechanics in Aethercrown.Core must use this interface.
    /// </summary>
    public interface IRandomProvider
    {
        /// <summary>
        /// Returns the next deterministic unsigned 64-bit integer.
        /// </summary>
        ulong NextUInt64();

        /// <summary>
        /// Returns a deterministic integer in the half-open interval [minInclusive, maxExclusive).
        /// </summary>
        int NextInt(int minInclusive, int maxExclusive);

        /// <summary>
        /// Returns an independent exact copy of the RNG state so GameState.DeepClone() yields identical rollouts.
        /// </summary>
        IRandomProvider Clone();
    }
}
