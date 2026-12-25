using System;
using System.Collections.Generic;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Simulation;

namespace Aethercrown.Core.Rules
{
    /// <summary>
    /// Executes parsed DSL clauses for all 24 commands in Docs/CARD_DATABASE.csv,
    /// including SpendSoul/Discard gates, IfRally/IfFlourish/IfApex conditions,
    /// and deterministic fallback target resolution with full GameEvent logging (Spec Fix 2).
    /// </summary>
    public sealed class EffectCommandExecutor
    {
        /// <summary>
        /// Executes a single <see cref="QueuedTrigger"/> against <paramref name="state"/>.
        /// </summary>
        public void ExecuteTrigger(
            GameState state,
            QueuedTrigger trigger,
            EffectTriggerStack triggerStack,
            List<GameEvent> events)
        {
            if (state.MatchResult != MatchResult.Ongoing)
            {
                return;
            }

            EffectClause clause = EffectScriptParser.ParseClause(trigger.RawClauseScript);
            PlayerState owner = state.GetPlayer(trigger.OwnerPlayerId);
            PlayerState opponent = state.GetOpponent(trigger.OwnerPlayerId);

            if (!EvaluateCondition(clause, owner, trigger.PriorCardsPlayedThisTurn))
            {
                return;
            }

            CardInstance sourceCard = state.FindCardByInstanceId(trigger.SourceInstanceId);
            int targetedCommandOrdinal = 0;

            for (int i = 0; i < clause.Commands.Count; i++)
            {
                if (state.MatchResult != MatchResult.Ongoing)
                {
                    break;
                }

                EffectCommandNode cmd = clause.Commands[i];
                bool gatePassed = ExecuteSingleCommand(
                    state,
                    trigger,
                    sourceCard,
                    owner,
                    opponent,
                    cmd,
                    triggerStack,
                    events,
                    ref targetedCommandOrdinal);

                if (!gatePassed)
                {
                    // SpendSoul / Discard gate failed: abort remaining chained commands in this clause.
                    break;
                }
            }
        }

        /// <summary>
        /// Inspects <paramref name="card"/>'s active state (<c>GetState(isEvolved)</c>) for a matching
        /// <paramref name="triggerType"/> clause containing <c>SpendSoul(amount)</c>.
        /// Returns <c>true</c> and outputs the Soul cost if an optional Soulcraft gate exists.
        /// </summary>
        public static bool TryGetOptionalSpendSoulCost(
            CardData card,
            TriggerType triggerType,
            bool isEvolved,
            out int soulCost)
        {
            soulCost = 0;
            if (card == null)
            {
                return false;
            }

            IReadOnlyList<string> scripts = card.GetState(isEvolved).EffectScripts;
            for (int i = 0; i < scripts.Count; i++)
            {
                string rawClause = scripts[i];
                if (!EffectScriptParser.ClauseMatchesTrigger(rawClause, triggerType))
                {
                    continue;
                }

                EffectClause parsed = EffectScriptParser.ParseClause(rawClause);
                for (int c = 0; c < parsed.Commands.Count; c++)
                {
                    if (parsed.Commands[c].CommandType == EffectCommandType.SpendSoul)
                    {
                        soulCost = parsed.Commands[c].IntArg0;
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Draws <paramref name="count"/> cards sequentially for <paramref name="player"/>,
        /// enforcing Empty Deck Loss (Reaper Rule) and the 9-card Hand cap (Burn to Graveyard).
        /// </summary>
        public static void DrawCards(GameState state, PlayerState player, int count, List<GameEvent> events)
        {
            for (int i = 0; i < count; i++)
            {
                if (state.MatchResult != MatchResult.Ongoing)
                {
                    return;
                }

                if (player.DeckInternal.Count == 0)
                {
                    events.Add(new EmptyDeckLossEvent(player.PlayerId));
                    state.MatchResult = player.PlayerId == 0 ? MatchResult.Player2Win : MatchResult.Player1Win;
                    state.CurrentPhase = TurnPhase.MatchOver;
                    events.Add(new MatchEndedEvent(
                        state.MatchResult,
                        player.PlayerId == 0
                            ? "Player 1 attempted to draw from an empty deck (Reaper Rule)."
                            : "Player 2 attempted to draw from an empty deck (Reaper Rule)."));
                    return;
                }

                CardInstance drawn = player.DeckInternal[0];
                player.DeckInternal.RemoveAt(0);

                if (player.HandInternal.Count >= PlayerState.MaxHandSize)
                {
                    drawn.CurrentZone = CardZone.Graveyard;
                    drawn.BoardSlotIndex = -1;
                    player.GraveyardInternal.Add(drawn);
                    player.SoulCount++;
                    events.Add(new SoulChangedEvent(player.PlayerId, player.SoulCount, 1));
                    events.Add(new CardBurnedEvent(player.PlayerId, drawn.InstanceId, drawn.Definition.CardId, "HandLimitOverflow"));
                }
                else
                {
                    drawn.CurrentZone = CardZone.Hand;
                    drawn.BoardSlotIndex = -1;
                    player.HandInternal.Add(drawn);
                    events.Add(new CardDrawnEvent(player.PlayerId, drawn.InstanceId, drawn.Definition.CardId));
                }
            }
        }

        /// <summary>
        /// Applies combat or effect damage to a Unit, resolving Barrier, Stealth break, Bane, and Drain (GDD Section 5.1).
        /// </summary>
        public static int ApplyUnitDamage(
            GameState state,
            CardInstance sourceCardOrNull,
            int sourceInstanceId,
            int sourceOwnerId,
            CardInstance target,
            int attemptedDamage,
            bool isCombatDamage,
            List<GameEvent> events)
        {
            if (attemptedDamage <= 0)
            {
                events.Add(new UnitDamagedEvent(
                    sourceInstanceId,
                    target.InstanceId,
                    attemptedDamage,
                    0,
                    false,
                    isCombatDamage,
                    target.CurrentHealth));
                return 0;
            }

            if (target.HasKeyword(KeywordMask.Barrier))
            {
                target.RemoveKeyword(CardKeyword.Barrier);
                events.Add(new BarrierBrokenEvent(target.InstanceId));
                events.Add(new UnitDamagedEvent(
                    sourceInstanceId,
                    target.InstanceId,
                    attemptedDamage,
                    0,
                    true,
                    isCombatDamage,
                    target.CurrentHealth));
                return 0;
            }

            target.CurrentHealth -= attemptedDamage;
            events.Add(new UnitDamagedEvent(
                sourceInstanceId,
                target.InstanceId,
                attemptedDamage,
                attemptedDamage,
                false,
                isCombatDamage,
                target.CurrentHealth));

            bool sourceIsUnit = sourceCardOrNull != null && sourceCardOrNull.Definition.CardType == CardType.Unit;
            if (sourceIsUnit)
            {
                if (sourceCardOrNull.HasKeyword(KeywordMask.Stealth))
                {
                    sourceCardOrNull.RemoveKeyword(CardKeyword.Stealth);
                    events.Add(new StealthBrokenEvent(sourceCardOrNull.InstanceId));
                }

                if (sourceCardOrNull.HasKeyword(KeywordMask.Bane) && target.InstanceId != sourceCardOrNull.InstanceId)
                {
                    target.MarkedForDestruction = true;
                }

                if (sourceCardOrNull.HasKeyword(KeywordMask.Drain) && state.ActivePlayerIndex == sourceOwnerId)
                {
                    HealLeaderInternal(state.GetPlayer(sourceOwnerId), sourceInstanceId, attemptedDamage, events);
                }
            }

            return attemptedDamage;
        }

        /// <summary>
        /// Applies damage to a Leader, handling Drain and Stealth break if the source is a Unit.
        /// </summary>
        public static void ApplyLeaderDamage(
            GameState state,
            CardInstance sourceCardOrNull,
            int sourceInstanceId,
            int sourceOwnerId,
            PlayerState targetPlayer,
            int damage,
            bool allowDrain,
            List<GameEvent> events)
        {
            if (damage <= 0)
            {
                return;
            }

            targetPlayer.LeaderHealth -= damage;
            events.Add(new LeaderDamagedEvent(sourceInstanceId, targetPlayer.PlayerId, damage, targetPlayer.LeaderHealth));

            bool sourceIsUnit = sourceCardOrNull != null && sourceCardOrNull.Definition.CardType == CardType.Unit;
            if (sourceIsUnit)
            {
                if (sourceCardOrNull.HasKeyword(KeywordMask.Stealth))
                {
                    sourceCardOrNull.RemoveKeyword(CardKeyword.Stealth);
                    events.Add(new StealthBrokenEvent(sourceCardOrNull.InstanceId));
                }

                if (allowDrain
                    && sourceCardOrNull.HasKeyword(KeywordMask.Drain)
                    && state.ActivePlayerIndex == sourceOwnerId)
                {
                    HealLeaderInternal(state.GetPlayer(sourceOwnerId), sourceInstanceId, damage, events);
                }
            }
        }

        /// <summary>
        /// Grants +<paramref name="charges"/> Attune charges to every card in <paramref name="owner"/>'s Hand with Attune.
        /// </summary>
        public static void ApplyAttunePulse(PlayerState owner, int charges, List<GameEvent> events)
        {
            if (charges <= 0)
            {
                return;
            }

            for (int i = 0; i < owner.HandInternal.Count; i++)
            {
                CardInstance handCard = owner.HandInternal[i];
                if (!handCard.HasKeyword(KeywordMask.Attune))
                {
                    continue;
                }

                handCard.ApplyAttuneCharges(charges);
                events.Add(new CardAttunedEvent(
                    owner.PlayerId,
                    handCard.InstanceId,
                    charges,
                    handCard.AttuneCharges,
                    handCard.CurrentManaCost));
            }
        }

        private static bool EvaluateCondition(EffectClause clause, PlayerState owner, int priorCardsPlayedThisTurn)
        {
            switch (clause.Condition)
            {
                case EffectConditionType.None:
                    return true;
                case EffectConditionType.IfRally:
                    return owner.TotalUnitsSummoned >= clause.ConditionParameter;
                case EffectConditionType.IfFlourish:
                    return priorCardsPlayedThisTurn >= clause.ConditionParameter;
                case EffectConditionType.IfApex:
                    return owner.MaxMana >= 7;
                default:
                    return false;
            }
        }

        private static bool ExecuteSingleCommand(
            GameState state,
            QueuedTrigger trigger,
            CardInstance sourceCard,
            PlayerState owner,
            PlayerState opponent,
            EffectCommandNode cmd,
            EffectTriggerStack triggerStack,
            List<GameEvent> events,
            ref int targetedCommandOrdinal)
        {
            switch (cmd.CommandType)
            {
                case EffectCommandType.AddSoul:
                {
                    owner.SoulCount += cmd.IntArg0;
                    events.Add(new SoulChangedEvent(owner.PlayerId, owner.SoulCount, cmd.IntArg0));
                    EmitNonTargetedResolution(trigger, cmd, events, true);
                    return true;
                }

                case EffectCommandType.SpendSoul:
                {
                    if (!trigger.SpendSoulChoice)
                    {
                        // Player/bot explicitly declined optional Soulcraft: bank Souls and abort chained clause commands.
                        events.Add(new EffectCommandResolvedEvent(
                            trigger.SourceInstanceId,
                            owner.PlayerId,
                            cmd.CommandName,
                            PlayerAction.NoTarget,
                            PlayerAction.NoTarget,
                            false,
                            false,
                            SpendSoulOutcome.Declined,
                            cmd.IntArg0));
                        return false;
                    }

                    if (owner.SoulCount < cmd.IntArg0)
                    {
                        events.Add(new EffectCommandResolvedEvent(
                            trigger.SourceInstanceId,
                            owner.PlayerId,
                            cmd.CommandName,
                            PlayerAction.NoTarget,
                            PlayerAction.NoTarget,
                            false,
                            false,
                            SpendSoulOutcome.Unaffordable,
                            cmd.IntArg0));
                        return false;
                    }

                    owner.SoulCount -= cmd.IntArg0;
                    events.Add(new SoulChangedEvent(owner.PlayerId, owner.SoulCount, -cmd.IntArg0));
                    events.Add(new EffectCommandResolvedEvent(
                        trigger.SourceInstanceId,
                        owner.PlayerId,
                        cmd.CommandName,
                        PlayerAction.NoTarget,
                        PlayerAction.NoTarget,
                        false,
                        true,
                        SpendSoulOutcome.Accepted,
                        cmd.IntArg0));
                    return true;
                }

                case EffectCommandType.AttuneCharge:
                {
                    ApplyAttunePulse(owner, cmd.IntArg0, events);
                    EmitNonTargetedResolution(trigger, cmd, events, true);
                    return true;
                }

                case EffectCommandType.BounceAlly:
                {
                    int requestedId = SelectRequestedTargetId(trigger, targetedCommandOrdinal);
                    targetedCommandOrdinal++;
                    CardInstance target = ResolveOtherAlliedUnitTarget(owner, trigger.SourceInstanceId, requestedId, out bool usedFallback);
                    int resolvedId = target != null ? target.InstanceId : PlayerAction.NoTarget;
                    events.Add(new EffectCommandResolvedEvent(
                        trigger.SourceInstanceId,
                        owner.PlayerId,
                        cmd.CommandName,
                        requestedId,
                        resolvedId,
                        usedFallback,
                        true));

                    if (target != null)
                    {
                        BounceBoardUnitToOwnerHand(owner, target, events);
                    }

                    return true;
                }

                case EffectCommandType.BounceEnemy:
                {
                    int requestedId = SelectRequestedTargetId(trigger, targetedCommandOrdinal);
                    targetedCommandOrdinal++;
                    CardInstance target = ResolveEnemyUnitTarget(opponent, requestedId, out bool usedFallback);
                    int resolvedId = target != null ? target.InstanceId : PlayerAction.NoTarget;
                    events.Add(new EffectCommandResolvedEvent(
                        trigger.SourceInstanceId,
                        owner.PlayerId,
                        cmd.CommandName,
                        requestedId,
                        resolvedId,
                        usedFallback,
                        true));

                    if (target != null)
                    {
                        BounceBoardUnitToOwnerHand(opponent, target, events);
                    }

                    return true;
                }

                case EffectCommandType.BuffAllAllies:
                {
                    EmitNonTargetedResolution(trigger, cmd, events, true);
                    for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
                    {
                        CardInstance ally = owner.BoardInternal[slot];
                        if (ally == null
                            || ally.Definition.CardType != CardType.Unit
                            || ally.InstanceId == trigger.SourceInstanceId
                            || !IsAliveOnBoard(ally))
                        {
                            continue;
                        }

                        ally.ApplyStatBuff(cmd.IntArg0, cmd.IntArg1, false, cmd.CommandName);
                        events.Add(new UnitStatsChangedEvent(
                            trigger.SourceInstanceId,
                            ally.InstanceId,
                            cmd.IntArg0,
                            cmd.IntArg1,
                            ally.CurrentAttack,
                            ally.CurrentHealth,
                            ally.MaxHealth));
                    }

                    return true;
                }

                case EffectCommandType.BuffAlly:
                {
                    int requestedId = SelectRequestedTargetId(trigger, targetedCommandOrdinal);
                    targetedCommandOrdinal++;
                    CardInstance target = ResolveOtherAlliedUnitTarget(owner, trigger.SourceInstanceId, requestedId, out bool usedFallback);
                    int resolvedId = target != null ? target.InstanceId : PlayerAction.NoTarget;
                    events.Add(new EffectCommandResolvedEvent(
                        trigger.SourceInstanceId,
                        owner.PlayerId,
                        cmd.CommandName,
                        requestedId,
                        resolvedId,
                        usedFallback,
                        true));

                    if (target != null)
                    {
                        target.ApplyStatBuff(cmd.IntArg0, cmd.IntArg1, false, cmd.CommandName);
                        events.Add(new UnitStatsChangedEvent(
                            trigger.SourceInstanceId,
                            target.InstanceId,
                            cmd.IntArg0,
                            cmd.IntArg1,
                            target.CurrentAttack,
                            target.CurrentHealth,
                            target.MaxHealth));
                    }

                    return true;
                }

                case EffectCommandType.BuffSelf:
                {
                    int resolvedId = sourceCard != null && IsAliveOnBoard(sourceCard)
                        ? sourceCard.InstanceId
                        : PlayerAction.NoTarget;
                    events.Add(new EffectCommandResolvedEvent(
                        trigger.SourceInstanceId,
                        owner.PlayerId,
                        cmd.CommandName,
                        trigger.SourceInstanceId,
                        resolvedId,
                        false,
                        true));

                    if (sourceCard != null && IsAliveOnBoard(sourceCard))
                    {
                        sourceCard.ApplyStatBuff(cmd.IntArg0, cmd.IntArg1, false, cmd.CommandName);
                        events.Add(new UnitStatsChangedEvent(
                            trigger.SourceInstanceId,
                            sourceCard.InstanceId,
                            cmd.IntArg0,
                            cmd.IntArg1,
                            sourceCard.CurrentAttack,
                            sourceCard.CurrentHealth,
                            sourceCard.MaxHealth));
                    }

                    return true;
                }

                case EffectCommandType.DamageAllEnemyUnits:
                {
                    EmitNonTargetedResolution(trigger, cmd, events, true);
                    for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
                    {
                        CardInstance enemy = opponent.BoardInternal[slot];
                        if (enemy == null
                            || enemy.Definition.CardType != CardType.Unit
                            || !IsAliveOnBoard(enemy))
                        {
                            continue;
                        }

                        ApplyUnitDamage(
                            state,
                            sourceCard,
                            trigger.SourceInstanceId,
                            owner.PlayerId,
                            enemy,
                            cmd.IntArg0,
                            false,
                            events);
                    }

                    return true;
                }

                case EffectCommandType.DamageLeader:
                {
                    EmitNonTargetedResolution(trigger, cmd, events, true);
                    ApplyLeaderDamage(
                        state,
                        sourceCard,
                        trigger.SourceInstanceId,
                        owner.PlayerId,
                        opponent,
                        cmd.IntArg0,
                        true,
                        events);
                    return true;
                }

                case EffectCommandType.DamageOwnLeader:
                {
                    EmitNonTargetedResolution(trigger, cmd, events, true);
                    ApplyLeaderDamage(
                        state,
                        sourceCard,
                        trigger.SourceInstanceId,
                        owner.PlayerId,
                        owner,
                        cmd.IntArg0,
                        false,
                        events);
                    return true;
                }

                case EffectCommandType.DamageSelf:
                {
                    int resolvedId = sourceCard != null && IsAliveOnBoard(sourceCard)
                        ? sourceCard.InstanceId
                        : PlayerAction.NoTarget;
                    events.Add(new EffectCommandResolvedEvent(
                        trigger.SourceInstanceId,
                        owner.PlayerId,
                        cmd.CommandName,
                        trigger.SourceInstanceId,
                        resolvedId,
                        false,
                        true));

                    if (sourceCard != null && IsAliveOnBoard(sourceCard))
                    {
                        ApplyUnitDamage(
                            state,
                            sourceCard,
                            trigger.SourceInstanceId,
                            owner.PlayerId,
                            sourceCard,
                            cmd.IntArg0,
                            false,
                            events);
                    }

                    return true;
                }

                case EffectCommandType.DamageUnit:
                {
                    int requestedId = SelectRequestedTargetId(trigger, targetedCommandOrdinal);
                    targetedCommandOrdinal++;
                    CardInstance target = ResolveEnemyUnitTarget(opponent, requestedId, out bool usedFallback);
                    int resolvedId = target != null ? target.InstanceId : PlayerAction.NoTarget;
                    events.Add(new EffectCommandResolvedEvent(
                        trigger.SourceInstanceId,
                        owner.PlayerId,
                        cmd.CommandName,
                        requestedId,
                        resolvedId,
                        usedFallback,
                        true));

                    if (target != null)
                    {
                        ApplyUnitDamage(
                            state,
                            sourceCard,
                            trigger.SourceInstanceId,
                            owner.PlayerId,
                            target,
                            cmd.IntArg0,
                            false,
                            events);
                    }

                    return true;
                }

                case EffectCommandType.DestroyRelic:
                {
                    int requestedId = SelectRequestedTargetId(trigger, targetedCommandOrdinal);
                    targetedCommandOrdinal++;
                    CardInstance target = ResolveRelicTarget(owner, opponent, requestedId, out PlayerState targetOwner, out bool usedFallback);
                    int resolvedId = target != null ? target.InstanceId : PlayerAction.NoTarget;
                    events.Add(new EffectCommandResolvedEvent(
                        trigger.SourceInstanceId,
                        owner.PlayerId,
                        cmd.CommandName,
                        requestedId,
                        resolvedId,
                        usedFallback,
                        true));

                    if (target != null && targetOwner != null)
                    {
                        triggerStack.DestroyBoardPermanent(state, targetOwner, target, "DestroyRelic", events);
                    }

                    return true;
                }

                case EffectCommandType.DestroyUnit:
                {
                    int requestedId = SelectRequestedTargetId(trigger, targetedCommandOrdinal);
                    targetedCommandOrdinal++;
                    CardInstance target = ResolveEnemyUnitTarget(opponent, requestedId, out bool usedFallback);
                    int resolvedId = target != null ? target.InstanceId : PlayerAction.NoTarget;
                    events.Add(new EffectCommandResolvedEvent(
                        trigger.SourceInstanceId,
                        owner.PlayerId,
                        cmd.CommandName,
                        requestedId,
                        resolvedId,
                        usedFallback,
                        true));

                    if (target != null)
                    {
                        triggerStack.DestroyBoardPermanent(state, opponent, target, "DestroyUnit", events);
                    }

                    return true;
                }

                case EffectCommandType.Discard:
                {
                    int count = cmd.IntArg0;
                    if (owner.HandInternal.Count < count)
                    {
                        events.Add(new EffectCommandResolvedEvent(
                            trigger.SourceInstanceId,
                            owner.PlayerId,
                            cmd.CommandName,
                            trigger.DiscardCardInstanceId,
                            PlayerAction.NoTarget,
                            false,
                            false));
                        return false;
                    }

                    for (int d = 0; d < count; d++)
                    {
                        int requestedDiscardId = d == 0 ? trigger.DiscardCardInstanceId : PlayerAction.NoTarget;
                        CardInstance toDiscard = ResolveDiscardTarget(owner, requestedDiscardId, out bool usedFallback);
                        events.Add(new EffectCommandResolvedEvent(
                            trigger.SourceInstanceId,
                            owner.PlayerId,
                            cmd.CommandName,
                            requestedDiscardId,
                            toDiscard.InstanceId,
                            usedFallback,
                            true));

                        owner.HandInternal.Remove(toDiscard);
                        toDiscard.CurrentZone = CardZone.Graveyard;
                        toDiscard.BoardSlotIndex = -1;
                        owner.GraveyardInternal.Add(toDiscard);
                        owner.SoulCount++;
                        events.Add(new SoulChangedEvent(owner.PlayerId, owner.SoulCount, 1));
                        events.Add(new CardDiscardedEvent(owner.PlayerId, toDiscard.InstanceId, toDiscard.Definition.CardId));
                    }

                    return true;
                }

                case EffectCommandType.Draw:
                {
                    EmitNonTargetedResolution(trigger, cmd, events, true);
                    DrawCards(state, owner, cmd.IntArg0, events);
                    return true;
                }

                case EffectCommandType.EvolveAlly:
                {
                    int requestedId = SelectRequestedTargetId(trigger, targetedCommandOrdinal);
                    targetedCommandOrdinal++;
                    CardInstance target = ResolveEvolvableAllyTarget(owner, requestedId, out bool usedFallback);
                    int resolvedId = target != null ? target.InstanceId : PlayerAction.NoTarget;
                    events.Add(new EffectCommandResolvedEvent(
                        trigger.SourceInstanceId,
                        owner.PlayerId,
                        cmd.CommandName,
                        requestedId,
                        resolvedId,
                        usedFallback,
                        true));

                    if (target != null)
                    {
                        // GDD Section 4.1: Auto-Evolution is free (no EP, no unlock turn, does not consume manual evolve).
                        target.ApplyEvolution();
                        events.Add(new UnitEvolvedEvent(
                            owner.PlayerId,
                            target.InstanceId,
                            target.Definition.CardId,
                            false,
                            target.CurrentAttack,
                            target.CurrentHealth,
                            target.MaxHealth,
                            target.ActiveKeywords));

                        int evoTargetId = trigger.SecondaryTargetInstanceId != PlayerAction.NoTarget
                            ? trigger.SecondaryTargetInstanceId
                            : PlayerAction.NoTarget;
                        triggerStack.EnqueueEvolutionWave(state, target, evoTargetId, PlayerAction.NoTarget);
                    }

                    return true;
                }

                case EffectCommandType.GainEP:
                {
                    int newEP = owner.CurrentEP + cmd.IntArg0;
                    if (newEP > owner.MaxEP)
                    {
                        newEP = owner.MaxEP;
                    }

                    owner.CurrentEP = newEP;
                    events.Add(new EvolutionPointsChangedEvent(owner.PlayerId, owner.CurrentEP, owner.MaxEP));
                    EmitNonTargetedResolution(trigger, cmd, events, true);
                    return true;
                }

                case EffectCommandType.GainMana:
                {
                    int newMana = owner.CurrentMana + cmd.IntArg0;
                    if (newMana > PlayerState.HardMaxMana)
                    {
                        newMana = PlayerState.HardMaxMana;
                    }

                    owner.CurrentMana = newMana;
                    events.Add(new ManaChangedEvent(owner.PlayerId, owner.CurrentMana, owner.MaxMana));
                    EmitNonTargetedResolution(trigger, cmd, events, true);
                    return true;
                }

                case EffectCommandType.HealLeader:
                {
                    EmitNonTargetedResolution(trigger, cmd, events, true);
                    HealLeaderInternal(owner, trigger.SourceInstanceId, cmd.IntArg0, events);
                    return true;
                }

                case EffectCommandType.HealUnit:
                {
                    int requestedId = SelectRequestedTargetId(trigger, targetedCommandOrdinal);
                    targetedCommandOrdinal++;
                    CardInstance target = ResolveHealAlliedUnitTarget(owner, requestedId, out bool usedFallback);
                    int resolvedId = target != null ? target.InstanceId : PlayerAction.NoTarget;
                    events.Add(new EffectCommandResolvedEvent(
                        trigger.SourceInstanceId,
                        owner.PlayerId,
                        cmd.CommandName,
                        requestedId,
                        resolvedId,
                        usedFallback,
                        true));

                    if (target != null)
                    {
                        int before = target.CurrentHealth;
                        int after = before + cmd.IntArg0;
                        if (after > target.MaxHealth)
                        {
                            after = target.MaxHealth;
                        }

                        target.CurrentHealth = after;
                        events.Add(new UnitHealedEvent(
                            trigger.SourceInstanceId,
                            target.InstanceId,
                            cmd.IntArg0,
                            after - before,
                            target.CurrentHealth));
                    }

                    return true;
                }

                case EffectCommandType.RampMana:
                {
                    int newMax = owner.MaxMana + cmd.IntArg0;
                    if (newMax > PlayerState.HardMaxMana)
                    {
                        newMax = PlayerState.HardMaxMana;
                    }

                    owner.MaxMana = newMax;
                    events.Add(new ManaChangedEvent(owner.PlayerId, owner.CurrentMana, owner.MaxMana));
                    EmitNonTargetedResolution(trigger, cmd, events, true);
                    return true;
                }

                case EffectCommandType.Summon:
                {
                    EmitNonTargetedResolution(trigger, cmd, events, true);
                    CardData summonDef = state.CardDatabase.GetCard(cmd.StringArg);
                    for (int s = 0; s < cmd.IntArg0; s++)
                    {
                        int slot = owner.FindFirstEmptyBoardSlot();
                        if (slot < 0)
                        {
                            // GDD Section 2.3: Board overflow fizzles/banishes (no OnPlay, no OnDeath, no Graveyard/SoulCount).
                            events.Add(new SummonFizzledEvent(owner.PlayerId, summonDef.CardId));
                            continue;
                        }

                        CardInstance summoned = state.CreateCardInstance(owner.PlayerId, summonDef, CardZone.Board);
                        summoned.BoardSlotIndex = slot;
                        summoned.SummonedOnTurn = owner.TurnNumber;
                        owner.BoardInternal[slot] = summoned;

                        if (summonDef.CardType == CardType.Unit)
                        {
                            owner.TotalUnitsSummoned++;
                        }

                        events.Add(new CardSummonedEvent(owner.PlayerId, summoned.InstanceId, summonDef.CardId, slot));
                        triggerStack.EnqueueCardTriggers(state, summoned, TriggerType.OnSummon, false);
                    }

                    return true;
                }

                default:
                    throw new InvalidOperationException("Unsupported EffectCommandType: " + cmd.CommandType);
            }
        }

        private static void EmitNonTargetedResolution(
            QueuedTrigger trigger,
            EffectCommandNode cmd,
            List<GameEvent> events,
            bool gatePassed)
        {
            events.Add(new EffectCommandResolvedEvent(
                trigger.SourceInstanceId,
                trigger.OwnerPlayerId,
                cmd.CommandName,
                PlayerAction.NoTarget,
                PlayerAction.NoTarget,
                false,
                gatePassed));
        }

        private static int SelectRequestedTargetId(QueuedTrigger trigger, int targetedCommandOrdinal)
        {
            if (trigger.ClauseOrderInBatch > 0 || targetedCommandOrdinal > 0)
            {
                if (trigger.SecondaryTargetInstanceId != PlayerAction.NoTarget)
                {
                    return trigger.SecondaryTargetInstanceId;
                }
            }

            return trigger.PrimaryTargetInstanceId;
        }

        private static bool IsAliveOnBoard(CardInstance card)
        {
            if (card == null || card.CurrentZone != CardZone.Board || card.MarkedForDestruction)
            {
                return false;
            }

            return card.Definition.CardType != CardType.Unit || card.CurrentHealth > 0;
        }

        private static CardInstance ResolveEnemyUnitTarget(PlayerState opponent, int requestedId, out bool usedFallback)
        {
            if (requestedId != PlayerAction.NoTarget)
            {
                CardInstance requested = opponent.FindCardOnBoard(requestedId);
                if (requested != null
                    && requested.Definition.CardType == CardType.Unit
                    && IsAliveOnBoard(requested)
                    && !requested.HasKeyword(KeywordMask.Stealth))
                {
                    usedFallback = false;
                    return requested;
                }
            }

            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance candidate = opponent.BoardInternal[slot];
                if (candidate != null
                    && candidate.Definition.CardType == CardType.Unit
                    && IsAliveOnBoard(candidate)
                    && !candidate.HasKeyword(KeywordMask.Stealth))
                {
                    usedFallback = true;
                    return candidate;
                }
            }

            usedFallback = requestedId != PlayerAction.NoTarget;
            return null;
        }

        private static CardInstance ResolveOtherAlliedUnitTarget(
            PlayerState owner,
            int sourceInstanceId,
            int requestedId,
            out bool usedFallback)
        {
            if (requestedId != PlayerAction.NoTarget && requestedId != sourceInstanceId)
            {
                CardInstance requested = owner.FindCardOnBoard(requestedId);
                if (requested != null
                    && requested.Definition.CardType == CardType.Unit
                    && IsAliveOnBoard(requested))
                {
                    usedFallback = false;
                    return requested;
                }
            }

            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance candidate = owner.BoardInternal[slot];
                if (candidate != null
                    && candidate.InstanceId != sourceInstanceId
                    && candidate.Definition.CardType == CardType.Unit
                    && IsAliveOnBoard(candidate))
                {
                    usedFallback = true;
                    return candidate;
                }
            }

            usedFallback = requestedId != PlayerAction.NoTarget;
            return null;
        }

        private static CardInstance ResolveEvolvableAllyTarget(PlayerState owner, int requestedId, out bool usedFallback)
        {
            if (requestedId != PlayerAction.NoTarget)
            {
                CardInstance requested = owner.FindCardOnBoard(requestedId);
                if (requested != null
                    && requested.Definition.CardType == CardType.Unit
                    && !requested.IsEvolved
                    && IsAliveOnBoard(requested))
                {
                    usedFallback = false;
                    return requested;
                }
            }

            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance candidate = owner.BoardInternal[slot];
                if (candidate != null
                    && candidate.Definition.CardType == CardType.Unit
                    && !candidate.IsEvolved
                    && IsAliveOnBoard(candidate))
                {
                    usedFallback = true;
                    return candidate;
                }
            }

            usedFallback = requestedId != PlayerAction.NoTarget;
            return null;
        }

        private static CardInstance ResolveHealAlliedUnitTarget(PlayerState owner, int requestedId, out bool usedFallback)
        {
            if (requestedId != PlayerAction.NoTarget)
            {
                CardInstance requested = owner.FindCardOnBoard(requestedId);
                if (requested != null
                    && requested.Definition.CardType == CardType.Unit
                    && IsAliveOnBoard(requested))
                {
                    usedFallback = false;
                    return requested;
                }
            }

            // Deterministic fallback: first damaged allied unit Slot 0..4, else first allied unit Slot 0..4.
            CardInstance firstAlive = null;
            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance candidate = owner.BoardInternal[slot];
                if (candidate != null
                    && candidate.Definition.CardType == CardType.Unit
                    && IsAliveOnBoard(candidate))
                {
                    if (firstAlive == null)
                    {
                        firstAlive = candidate;
                    }

                    if (candidate.CurrentHealth < candidate.MaxHealth)
                    {
                        usedFallback = true;
                        return candidate;
                    }
                }
            }

            usedFallback = firstAlive != null || requestedId != PlayerAction.NoTarget;
            return firstAlive;
        }

        private static CardInstance ResolveRelicTarget(
            PlayerState owner,
            PlayerState opponent,
            int requestedId,
            out PlayerState targetOwner,
            out bool usedFallback)
        {
            if (requestedId != PlayerAction.NoTarget)
            {
                CardInstance enemyRequested = opponent.FindCardOnBoard(requestedId);
                if (enemyRequested != null && enemyRequested.Definition.CardType == CardType.Relic && IsAliveOnBoard(enemyRequested))
                {
                    targetOwner = opponent;
                    usedFallback = false;
                    return enemyRequested;
                }

                CardInstance allyRequested = owner.FindCardOnBoard(requestedId);
                if (allyRequested != null && allyRequested.Definition.CardType == CardType.Relic && IsAliveOnBoard(allyRequested))
                {
                    targetOwner = owner;
                    usedFallback = false;
                    return allyRequested;
                }
            }

            // Fallback prefers opponent Relics Slot 0..4, then allied Relics Slot 0..4.
            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance candidate = opponent.BoardInternal[slot];
                if (candidate != null && candidate.Definition.CardType == CardType.Relic && IsAliveOnBoard(candidate))
                {
                    targetOwner = opponent;
                    usedFallback = true;
                    return candidate;
                }
            }

            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance candidate = owner.BoardInternal[slot];
                if (candidate != null && candidate.Definition.CardType == CardType.Relic && IsAliveOnBoard(candidate))
                {
                    targetOwner = owner;
                    usedFallback = true;
                    return candidate;
                }
            }

            targetOwner = null;
            usedFallback = requestedId != PlayerAction.NoTarget;
            return null;
        }

        private static CardInstance ResolveDiscardTarget(PlayerState owner, int requestedId, out bool usedFallback)
        {
            if (requestedId != PlayerAction.NoTarget)
            {
                CardInstance requested = owner.FindCardInHand(requestedId);
                if (requested != null)
                {
                    usedFallback = false;
                    return requested;
                }
            }

            usedFallback = true;
            return owner.HandInternal[0];
        }

        private static void BounceBoardUnitToOwnerHand(PlayerState cardOwner, CardInstance unit, List<GameEvent> events)
        {
            int slot = unit.BoardSlotIndex;
            if (slot >= 0 && slot < PlayerState.BoardCapacity && cardOwner.BoardInternal[slot] == unit)
            {
                cardOwner.BoardInternal[slot] = null;
            }

            unit.ResetToBaseForHand();

            if (cardOwner.HandInternal.Count >= PlayerState.MaxHandSize)
            {
                unit.CurrentZone = CardZone.Graveyard;
                cardOwner.GraveyardInternal.Add(unit);
                cardOwner.SoulCount++;
                events.Add(new SoulChangedEvent(cardOwner.PlayerId, cardOwner.SoulCount, 1));
                events.Add(new CardBurnedEvent(cardOwner.PlayerId, unit.InstanceId, unit.Definition.CardId, "BounceHandOverflow"));
                events.Add(new CardBouncedEvent(cardOwner.PlayerId, unit.InstanceId, true));
            }
            else
            {
                unit.CurrentZone = CardZone.Hand;
                cardOwner.HandInternal.Add(unit);
                events.Add(new CardBouncedEvent(cardOwner.PlayerId, unit.InstanceId, false));
            }
        }

        private static void HealLeaderInternal(PlayerState targetPlayer, int sourceInstanceId, int requestedHeal, List<GameEvent> events)
        {
            if (requestedHeal <= 0)
            {
                return;
            }

            int before = targetPlayer.LeaderHealth;
            int after = before + requestedHeal;
            if (after > targetPlayer.MaxLeaderHealth)
            {
                after = targetPlayer.MaxLeaderHealth;
            }

            targetPlayer.LeaderHealth = after;
            events.Add(new LeaderHealedEvent(
                sourceInstanceId,
                targetPlayer.PlayerId,
                requestedHeal,
                after - before,
                targetPlayer.LeaderHealth));
        }
    }
}
