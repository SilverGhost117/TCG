using System;
using System.Collections.Generic;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Simulation;

namespace Aethercrown.Core.Rules
{
    /// <summary>
    /// Validates and resolves combat declarations enforcing Summoning Sickness, Rush vs. Haste,
    /// Ward, Stealth, Barrier, Bane, and active-turn Drain (GDD Sections 2.5, 4.3, and 5.1).
    /// </summary>
    public sealed class CombatResolver
    {
        /// <summary>
        /// Validates whether a <see cref="PlayerActionType.DeclareAttack"/> command is legal in <paramref name="state"/>.
        /// </summary>
        public ActionValidationResult ValidateAttack(GameState state, PlayerAction action)
        {
            PlayerState attackerOwner = state.GetPlayer(action.PlayerId);
            PlayerState defenderOwner = state.GetOpponent(action.PlayerId);

            CardInstance attacker = attackerOwner.FindCardOnBoard(action.SourceInstanceId);
            if (attacker == null || attacker.Definition.CardType != CardType.Unit)
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.UnitNotOnBoard,
                    "Attacking unit was not found on the active player's board.");
            }

            if (attacker.AttacksUsedThisTurn >= attacker.MaxAttacksPerTurn)
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.NoAttacksRemaining,
                    "Unit has no attacks remaining this turn.");
            }

            bool isAttackingLeader = action.PrimaryTargetInstanceId == PlayerAction.NoTarget;
            bool summonedThisTurn = attacker.SummonedOnTurn == attackerOwner.TurnNumber;

            if (summonedThisTurn)
            {
                bool hasHaste = attacker.HasKeyword(KeywordMask.Haste);
                bool hasRush = attacker.HasKeyword(KeywordMask.Rush);

                if (!hasHaste && !hasRush)
                {
                    return ActionValidationResult.Invalid(
                        ActionValidationErrorCode.CannotAttackSummoningSick,
                        "Unit was summoned this turn and has Summoning Sickness.");
                }

                if (isAttackingLeader && !hasHaste)
                {
                    return ActionValidationResult.Invalid(
                        ActionValidationErrorCode.CannotAttackLeaderWithRushOnly,
                        "Units with Rush (including Evolution Rush) cannot attack the enemy Leader on the turn they entered play.");
                }
            }

            bool enemyHasWard = defenderOwner.HasActiveWardUnit();

            if (isAttackingLeader)
            {
                if (enemyHasWard)
                {
                    return ActionValidationResult.Invalid(
                        ActionValidationErrorCode.MustAttackWard,
                        "Cannot attack the enemy Leader while the opponent controls a Unit with Ward.");
                }

                return ActionValidationResult.Valid();
            }

            CardInstance target = defenderOwner.FindCardOnBoard(action.PrimaryTargetInstanceId);
            if (target == null || target.Definition.CardType != CardType.Unit)
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.InvalidAttackTarget,
                    "Attack target was not found as a Unit on the opponent's board.");
            }

            if (target.HasKeyword(KeywordMask.Stealth))
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.TargetHasStealth,
                    "Cannot target an enemy Unit with Stealth.");
            }

            if (enemyHasWard && !target.HasKeyword(KeywordMask.Ward))
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.MustAttackWard,
                    "Must attack an enemy Unit with Ward before attacking non-Ward Units.");
            }

            return ActionValidationResult.Valid();
        }

        /// <summary>
        /// Resolves a pre-validated <see cref="PlayerActionType.DeclareAttack"/> command and drains the trigger stack.
        /// </summary>
        public void ResolveAttack(
            GameState state,
            PlayerAction action,
            EffectTriggerStack triggerStack,
            List<GameEvent> events)
        {
            PlayerState attackerOwner = state.GetPlayer(action.PlayerId);
            PlayerState defenderOwner = state.GetOpponent(action.PlayerId);
            CardInstance attacker = attackerOwner.FindCardOnBoard(action.SourceInstanceId);

            attacker.AttacksUsedThisTurn++;
            events.Add(new AttackDeclaredEvent(
                attackerOwner.PlayerId,
                attacker.InstanceId,
                defenderOwner.PlayerId,
                action.PrimaryTargetInstanceId));

            // GDD Section 5.1: Stealth is lost immediately when attacking.
            if (attacker.HasKeyword(KeywordMask.Stealth))
            {
                attacker.RemoveKeyword(CardKeyword.Stealth);
                events.Add(new StealthBrokenEvent(attacker.InstanceId));
            }

            // Spec Fix 3: Enqueue OnAttack strictly from active state.
            triggerStack.EnqueueCardTriggers(state, attacker, TriggerType.OnAttack, attacker.IsEvolved, action.PrimaryTargetInstanceId);
            if (state.PendingTriggerQueueInternal.Count > 0)
            {
                triggerStack.Drain(state, events);
                if (state.MatchResult != MatchResult.Ongoing || attacker.CurrentZone != CardZone.Board)
                {
                    return;
                }
            }

            if (action.PrimaryTargetInstanceId == PlayerAction.NoTarget)
            {
                EffectCommandExecutor.ApplyLeaderDamage(
                    state,
                    attacker,
                    attacker.InstanceId,
                    attackerOwner.PlayerId,
                    defenderOwner,
                    attacker.CurrentAttack,
                    true,
                    events);
            }
            else
            {
                CardInstance defender = defenderOwner.FindCardOnBoard(action.PrimaryTargetInstanceId);
                if (defender != null && defender.CurrentZone == CardZone.Board)
                {
                    int attackerDamage = attacker.CurrentAttack;
                    int defenderDamage = defender.CurrentAttack;

                    // Simultaneous combat exchange.
                    EffectCommandExecutor.ApplyUnitDamage(
                        state,
                        attacker,
                        attacker.InstanceId,
                        attackerOwner.PlayerId,
                        defender,
                        attackerDamage,
                        true,
                        events);

                    EffectCommandExecutor.ApplyUnitDamage(
                        state,
                        defender,
                        defender.InstanceId,
                        defenderOwner.PlayerId,
                        attacker,
                        defenderDamage,
                        true,
                        events);
                }
            }

            triggerStack.Drain(state, events);
        }
    }
}
