using System;

namespace Aethercrown.Core.Simulation
{
    /// <summary>
    /// Immutable Attack/Health stat modifier applied to a live <see cref="CardInstance"/>.
    /// </summary>
    public readonly struct StatModifier : IEquatable<StatModifier>
    {
        /// <summary>Gets the Attack delta applied by this modifier.</summary>
        public int AttackDelta { get; }

        /// <summary>Gets the Health delta applied by this modifier.</summary>
        public int HealthDelta { get; }

        /// <summary>Gets whether this modifier expires during TurnEndPhase.</summary>
        public bool ExpiresAtTurnEnd { get; }

        /// <summary>Gets an optional tag identifying the source of this modifier.</summary>
        public string SourceTag { get; }

        /// <summary>
        /// Initializes a new <see cref="StatModifier"/>.
        /// </summary>
        public StatModifier(int attackDelta, int healthDelta, bool expiresAtTurnEnd, string sourceTag)
        {
            AttackDelta = attackDelta;
            HealthDelta = healthDelta;
            ExpiresAtTurnEnd = expiresAtTurnEnd;
            SourceTag = sourceTag ?? string.Empty;
        }

        /// <inheritdoc />
        public bool Equals(StatModifier other)
        {
            return AttackDelta == other.AttackDelta
                && HealthDelta == other.HealthDelta
                && ExpiresAtTurnEnd == other.ExpiresAtTurnEnd
                && string.Equals(SourceTag, other.SourceTag, StringComparison.Ordinal);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is StatModifier other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = AttackDelta;
                hash = (hash * 397) ^ HealthDelta;
                hash = (hash * 397) ^ (ExpiresAtTurnEnd ? 1 : 0);
                return hash;
            }
        }
    }
}
