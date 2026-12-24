using Aethercrown.Core.Random;
using Aethercrown.Core.Simulation;

namespace Aethercrown.Core.Net
{
    /// <summary>
    /// Deterministic, cross-platform 64-bit FNV-1a hasher for <see cref="GameState"/>.
    /// Never invokes object.GetHashCode() or string.GetHashCode(), uses int/ulong math only,
    /// and allocates zero heap memory.
    /// </summary>
    public static class GameStateHasher
    {
        private const ulong FnvOffsetBasis = 14695981039346656037UL;
        private const ulong FnvPrime = 1099511628211UL;

        /// <summary>
        /// Computes a deterministic 64-bit hash representing the entire authoritative <see cref="GameState"/>.
        /// Guarantees a non-zero hash value (remaps 0 to 1) so 0 can safely denote an unset hash.
        /// </summary>
        public static ulong ComputeHash(GameState state)
        {
            if (state == null)
            {
                return 0UL;
            }

            ulong hash = FnvOffsetBasis;

            MixUInt64(ref hash, state.MatchSeed);
            MixInt32(ref hash, state.ActivePlayerIndex);
            MixInt32(ref hash, state.FirstPlayerIndex);
            MixInt32(ref hash, state.GlobalTurnCount);
            MixInt32(ref hash, (int)state.CurrentPhase);
            MixInt32(ref hash, (int)state.MatchResult);
            MixInt32(ref hash, state.NextInstanceId);
            MixInt32(ref hash, state.TriggerResolutionDepth);

            if (state.Random is Xoshiro256StarStarRandom xoshiro)
            {
                xoshiro.GetState(out ulong s0, out ulong s1, out ulong s2, out ulong s3);
                MixUInt64(ref hash, s0);
                MixUInt64(ref hash, s1);
                MixUInt64(ref hash, s2);
                MixUInt64(ref hash, s3);
            }

            MixPlayerState(ref hash, state.Player0);
            MixPlayerState(ref hash, state.Player1);

            MixInt32(ref hash, state.PendingTriggerQueue.Count);
            for (int i = 0; i < state.PendingTriggerQueue.Count; i++)
            {
                QueuedTrigger t = state.PendingTriggerQueue[i];
                MixInt32(ref hash, t.SourceInstanceId);
                MixString(ref hash, t.SourceCardId);
                MixInt32(ref hash, t.OwnerPlayerId);
                MixBool(ref hash, t.SourceWasEvolved);
                MixString(ref hash, t.RawClauseScript);
                MixInt32(ref hash, t.PrimaryTargetInstanceId);
                MixInt32(ref hash, t.SecondaryTargetInstanceId);
                MixInt32(ref hash, t.DiscardCardInstanceId);
                MixInt32(ref hash, t.PriorCardsPlayedThisTurn);
                MixInt32(ref hash, t.ClauseOrderInBatch);
                MixBool(ref hash, t.SpendSoulChoice);
            }

            return hash == 0UL ? 1UL : hash;
        }

        /// <summary>
        /// Computes a deterministic 64-bit FNV-1a hash of a <see cref="MatchCommandEnvelope"/>,
        /// covering MatchId, Seq, PlayerSlot, ExpectedStateHash, and all <see cref="PlayerAction"/> fields
        /// including <see cref="PlayerAction.SpendSoulChoice"/> so PvP peers and replay logs stay 1:1.
        /// </summary>
        public static ulong ComputeEnvelopeHash(MatchCommandEnvelope envelope)
        {
            if (envelope == null)
            {
                return 0UL;
            }

            ulong hash = FnvOffsetBasis;
            MixString(ref hash, envelope.MatchId);
            MixInt32(ref hash, envelope.Seq);
            MixInt32(ref hash, envelope.PlayerSlot);
            MixUInt64(ref hash, envelope.ExpectedStateHash);

            PlayerAction action = envelope.PlayerAction;
            if (action != null)
            {
                MixInt32(ref hash, (int)action.ActionType);
                MixInt32(ref hash, action.PlayerId);
                MixInt32(ref hash, action.SourceInstanceId);
                MixInt32(ref hash, action.PrimaryTargetInstanceId);
                MixInt32(ref hash, action.SecondaryTargetInstanceId);
                MixInt32(ref hash, action.DiscardCardInstanceId);
                MixBool(ref hash, action.SpendSoulChoice);

                MixInt32(ref hash, action.MulliganCardInstanceIds.Count);
                for (int i = 0; i < action.MulliganCardInstanceIds.Count; i++)
                {
                    MixInt32(ref hash, action.MulliganCardInstanceIds[i]);
                }
            }

            return hash == 0UL ? 1UL : hash;
        }

        private static void MixPlayerState(ref ulong hash, PlayerState player)
        {
            MixInt32(ref hash, player.PlayerId);
            MixInt32(ref hash, (int)player.MainFaction);
            MixInt32(ref hash, player.LeaderHealth);
            MixInt32(ref hash, player.MaxLeaderHealth);
            MixInt32(ref hash, player.CurrentMana);
            MixInt32(ref hash, player.MaxMana);
            MixInt32(ref hash, player.CurrentEP);
            MixInt32(ref hash, player.MaxEP);
            MixInt32(ref hash, player.EvoUnlockTurn);
            MixBool(ref hash, player.HasManuallyEvolvedThisTurn);
            MixBool(ref hash, player.HasSubmittedMulligan);
            MixInt32(ref hash, player.TurnNumber);
            MixInt32(ref hash, player.CardsPlayedThisTurn);
            MixInt32(ref hash, player.TotalUnitsSummoned);
            MixInt32(ref hash, player.SoulCount);

            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance unit = player.Board[slot];
                MixBool(ref hash, unit != null);
                if (unit != null)
                {
                    MixCardInstance(ref hash, unit);
                }
            }

            MixCardList(ref hash, player.Deck);
            MixCardList(ref hash, player.Hand);
            MixCardList(ref hash, player.Graveyard);
            MixCardList(ref hash, player.Banished);
        }

        private static void MixCardList(ref ulong hash, System.Collections.Generic.IReadOnlyList<CardInstance> list)
        {
            MixInt32(ref hash, list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                MixCardInstance(ref hash, list[i]);
            }
        }

        private static void MixCardInstance(ref ulong hash, CardInstance card)
        {
            MixInt32(ref hash, card.InstanceId);
            MixInt32(ref hash, card.OwnerPlayerId);
            MixString(ref hash, card.Definition.CardId);
            MixInt32(ref hash, (int)card.CurrentZone);
            MixInt32(ref hash, card.BoardSlotIndex);
            MixBool(ref hash, card.IsEvolved);
            MixInt32(ref hash, card.CurrentManaCost);
            MixInt32(ref hash, card.CurrentAttack);
            MixInt32(ref hash, card.CurrentHealth);
            MixInt32(ref hash, card.MaxHealth);
            MixUInt32(ref hash, (uint)card.ActiveKeywords);
            MixInt32(ref hash, card.AttuneCharges);
            MixInt32(ref hash, card.AttacksUsedThisTurn);
            MixInt32(ref hash, card.MaxAttacksPerTurn);
            MixInt32(ref hash, card.SummonedOnTurn);
            MixBool(ref hash, card.MarkedForDestruction);

            MixInt32(ref hash, card.Modifiers.Count);
            for (int i = 0; i < card.Modifiers.Count; i++)
            {
                StatModifier mod = card.Modifiers[i];
                MixInt32(ref hash, mod.AttackDelta);
                MixInt32(ref hash, mod.HealthDelta);
                MixBool(ref hash, mod.ExpiresAtTurnEnd);
                MixString(ref hash, mod.SourceTag);
            }
        }

        private static void MixByte(ref ulong hash, byte value)
        {
            hash ^= value;
            hash *= FnvPrime;
        }

        private static void MixBool(ref ulong hash, bool value)
        {
            MixByte(ref hash, value ? (byte)1 : (byte)0);
        }

        private static void MixInt32(ref ulong hash, int value)
        {
            MixUInt32(ref hash, unchecked((uint)value));
        }

        private static void MixUInt32(ref ulong hash, uint value)
        {
            MixByte(ref hash, (byte)(value & 0xFFu));
            MixByte(ref hash, (byte)((value >> 8) & 0xFFu));
            MixByte(ref hash, (byte)((value >> 16) & 0xFFu));
            MixByte(ref hash, (byte)((value >> 24) & 0xFFu));
        }

        private static void MixUInt64(ref ulong hash, ulong value)
        {
            MixUInt32(ref hash, (uint)(value & 0xFFFFFFFFUL));
            MixUInt32(ref hash, (uint)(value >> 32));
        }

        private static void MixString(ref ulong hash, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                MixInt32(ref hash, 0);
                return;
            }

            MixInt32(ref hash, value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                MixByte(ref hash, (byte)(c & 0xFF));
                MixByte(ref hash, (byte)((c >> 8) & 0xFF));
            }
        }
    }
}
