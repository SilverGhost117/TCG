using System;
using System.Collections.Generic;

namespace Aethercrown.Core.Simulation
{
    /// <summary>
    /// Supported player command categories defined in GDD Section 7.2.
    /// </summary>
    public enum PlayerActionType
    {
        /// <summary>Submit 0..3 opening hand card InstanceIds to mulligan.</summary>
        SubmitMulligan = 0,

        /// <summary>Play a Unit, Spell, or Relic from Hand.</summary>
        PlayCard = 1,

        /// <summary>Manually spend 1 EP to Evolve an allied Unit.</summary>
        EvolveUnit = 2,

        /// <summary>Command a ready allied Unit to attack an enemy Unit or enemy Leader.</summary>
        DeclareAttack = 3,

        /// <summary>Voluntarily end the active player's MainPhase.</summary>
        EndTurn = 4,

        /// <summary>Immediately forfeit the match.</summary>
        Concede = 5
    }

    /// <summary>
    /// Immutable player intent command submitted to <see cref="Rules.TurnPhaseMachine"/>.
    /// Unity presentation code must communicate exclusively via <see cref="PlayerAction"/> commands.
    /// </summary>
    public sealed class PlayerAction
    {
        /// <summary>Sentinel value representing no target specified (or enemy Leader for DeclareAttack).</summary>
        public const int NoTarget = -1;

        private readonly int[] _mulliganCardInstanceIds;

        /// <summary>Gets the action kind.</summary>
        public PlayerActionType ActionType { get; }

        /// <summary>Gets the seat index (0 or 1) of the acting player.</summary>
        public int PlayerId { get; }

        /// <summary>Gets the acting card or unit InstanceId (PlayCard, EvolveUnit, DeclareAttack).</summary>
        public int SourceInstanceId { get; }

        /// <summary>Gets the primary target InstanceId (-1 if none or enemy Leader on DeclareAttack).</summary>
        public int PrimaryTargetInstanceId { get; }

        /// <summary>Gets the optional secondary target InstanceId for multi-clause effects such as SYL_006 (-1 if none).</summary>
        public int SecondaryTargetInstanceId { get; }

        /// <summary>Gets the optional card InstanceId in Hand to discard for Discard(X) effects (-1 for deterministic fallback).</summary>
        public int DiscardCardInstanceId { get; }

        /// <summary>
        /// Gets whether the player elects to pay optional Soulcraft (<c>SpendSoul(X)</c>) gates triggered by this action.
        /// Defaults to <c>true</c> for backwards compatibility with automated bots, replays, and BalanceSim.
        /// </summary>
        public bool SpendSoulChoice { get; }

        /// <summary>Gets the read-only list of opening hand InstanceIds selected to replace during Mulligan.</summary>
        public IReadOnlyList<int> MulliganCardInstanceIds { get; }

        private PlayerAction(
            PlayerActionType actionType,
            int playerId,
            int sourceInstanceId,
            int primaryTargetInstanceId,
            int secondaryTargetInstanceId,
            int discardCardInstanceId,
            int[] mulliganCardInstanceIds,
            bool spendSoulChoice = true)
        {
            ActionType = actionType;
            PlayerId = playerId;
            SourceInstanceId = sourceInstanceId;
            PrimaryTargetInstanceId = primaryTargetInstanceId;
            SecondaryTargetInstanceId = secondaryTargetInstanceId;
            DiscardCardInstanceId = discardCardInstanceId;
            SpendSoulChoice = spendSoulChoice;
            _mulliganCardInstanceIds = mulliganCardInstanceIds ?? Array.Empty<int>();
            MulliganCardInstanceIds = Array.AsReadOnly(_mulliganCardInstanceIds);
        }

        /// <summary>Creates a <see cref="PlayerActionType.SubmitMulligan"/> command.</summary>
        public static PlayerAction SubmitMulligan(int playerId, IReadOnlyList<int> mulliganCardInstanceIds)
        {
            int[] copy;
            if (mulliganCardInstanceIds == null || mulliganCardInstanceIds.Count == 0)
            {
                copy = Array.Empty<int>();
            }
            else
            {
                copy = new int[mulliganCardInstanceIds.Count];
                for (int i = 0; i < mulliganCardInstanceIds.Count; i++)
                {
                    copy[i] = mulliganCardInstanceIds[i];
                }
            }

            return new PlayerAction(
                PlayerActionType.SubmitMulligan,
                playerId,
                NoTarget,
                NoTarget,
                NoTarget,
                NoTarget,
                copy,
                true);
        }

        /// <summary>Creates a <see cref="PlayerActionType.PlayCard"/> command.</summary>
        public static PlayerAction PlayCard(
            int playerId,
            int cardInstanceId,
            int primaryTargetInstanceId = NoTarget,
            int secondaryTargetInstanceId = NoTarget,
            int discardCardInstanceId = NoTarget,
            bool spendSoulChoice = true)
        {
            return new PlayerAction(
                PlayerActionType.PlayCard,
                playerId,
                cardInstanceId,
                primaryTargetInstanceId,
                secondaryTargetInstanceId,
                discardCardInstanceId,
                Array.Empty<int>(),
                spendSoulChoice);
        }

        /// <summary>Creates a manual <see cref="PlayerActionType.EvolveUnit"/> command.</summary>
        public static PlayerAction EvolveUnit(
            int playerId,
            int unitInstanceId,
            int primaryTargetInstanceId = NoTarget,
            int secondaryTargetInstanceId = NoTarget,
            bool spendSoulChoice = true)
        {
            return new PlayerAction(
                PlayerActionType.EvolveUnit,
                playerId,
                unitInstanceId,
                primaryTargetInstanceId,
                secondaryTargetInstanceId,
                NoTarget,
                Array.Empty<int>(),
                spendSoulChoice);
        }

        /// <summary>
        /// Creates a <see cref="PlayerActionType.DeclareAttack"/> command.
        /// Pass <see cref="NoTarget"/> (-1) for <paramref name="targetInstanceId"/> to attack the enemy Leader.
        /// </summary>
        public static PlayerAction DeclareAttack(int playerId, int attackerInstanceId, int targetInstanceId = NoTarget)
        {
            return new PlayerAction(
                PlayerActionType.DeclareAttack,
                playerId,
                attackerInstanceId,
                targetInstanceId,
                NoTarget,
                NoTarget,
                Array.Empty<int>(),
                true);
        }

        /// <summary>Creates a <see cref="PlayerActionType.EndTurn"/> command.</summary>
        public static PlayerAction EndTurn(int playerId)
        {
            return new PlayerAction(
                PlayerActionType.EndTurn,
                playerId,
                NoTarget,
                NoTarget,
                NoTarget,
                NoTarget,
                Array.Empty<int>(),
                true);
        }

        /// <summary>Creates a <see cref="PlayerActionType.Concede"/> command.</summary>
        public static PlayerAction Concede(int playerId)
        {
            return new PlayerAction(
                PlayerActionType.Concede,
                playerId,
                NoTarget,
                NoTarget,
                NoTarget,
                NoTarget,
                Array.Empty<int>(),
                true);
        }
    }
}
