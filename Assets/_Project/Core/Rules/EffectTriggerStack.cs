using System;
using System.Collections.Generic;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Simulation;

namespace Aethercrown.Core.Rules
{
    /// <summary>
    /// Deterministic wave-based FIFO trigger resolution stack with a 64-wave recursion safeguard (GDD Section 7.2).
    /// Reads triggers strictly from CardData.GetState(IsEvolved) (Spec Fix 3) and stores its pending queue inside
    /// <see cref="GameState"/> so mid-stack <see cref="GameState.DeepClone()"/> achieves 100% parity.
    /// </summary>
    public sealed class EffectTriggerStack
    {
        /// <summary>Hard maximum number of nested resolution waves allowed before halting safely.</summary>
        public const int MaxResolutionWaves = 64;

        private readonly EffectCommandExecutor _executor;

        /// <summary>
        /// Initializes a new <see cref="EffectTriggerStack"/> with an <see cref="EffectCommandExecutor"/>.
        /// </summary>
        public EffectTriggerStack(EffectCommandExecutor executor)
        {
            _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        }

        /// <summary>
        /// Enqueues all clauses matching <paramref name="triggerType"/> strictly from
        /// <c>source.Definition.GetState(useEvolvedState)</c> (Spec Fix 3: zero Base/Evo script merging).
        /// </summary>
        public void EnqueueCardTriggers(
            GameState state,
            CardInstance source,
            TriggerType triggerType,
            bool useEvolvedState,
            int primaryTargetInstanceId = PlayerAction.NoTarget,
            int secondaryTargetInstanceId = PlayerAction.NoTarget,
            int discardCardInstanceId = PlayerAction.NoTarget,
            int priorCardsPlayedThisTurn = 0,
            bool spendSoulChoice = true)
        {
            if (state == null || source == null)
            {
                return;
            }

            // Spec Fix 3: Read triggers exclusively from CardData.GetState(isEvolved).
            IReadOnlyList<string> scripts = source.Definition.GetState(useEvolvedState).EffectScripts;
            int clauseOrder = 0;

            for (int i = 0; i < scripts.Count; i++)
            {
                string rawClause = scripts[i];
                if (!EffectScriptParser.ClauseMatchesTrigger(rawClause, triggerType))
                {
                    continue;
                }

                state.PendingTriggerQueueInternal.Add(new QueuedTrigger(
                    source.InstanceId,
                    source.Definition.CardId,
                    source.OwnerPlayerId,
                    useEvolvedState,
                    rawClause,
                    primaryTargetInstanceId,
                    secondaryTargetInstanceId,
                    discardCardInstanceId,
                    priorCardsPlayedThisTurn,
                    clauseOrder,
                    spendSoulChoice));
                clauseOrder++;
            }
        }

        /// <summary>
        /// Enqueues the deterministic Evolution FIFO wave defined in GDD Section 4.4:
        /// 1. Evolving unit's own OnEvolve triggers (strictly from EvolvedState).
        /// 2. Active/owning player's board OnAllyEvolve triggers (Slot 0 -&gt; 4).
        /// 3. Opponent's board OnEnemyEvolve triggers (Slot 0 -&gt; 4).
        /// </summary>
        public void EnqueueEvolutionWave(
            GameState state,
            CardInstance evolvedUnit,
            int primaryTargetInstanceId = PlayerAction.NoTarget,
            int secondaryTargetInstanceId = PlayerAction.NoTarget,
            bool spendSoulChoice = true)
        {
            if (state == null || evolvedUnit == null)
            {
                return;
            }

            // 1. Evolving unit's own OnEvolve (strictly Evolved state).
            EnqueueCardTriggers(
                state,
                evolvedUnit,
                TriggerType.OnEvolve,
                true,
                primaryTargetInstanceId,
                secondaryTargetInstanceId,
                PlayerAction.NoTarget,
                0,
                spendSoulChoice);

            // 2. Allied board OnAllyEvolve (Slot 0 -> 4).
            PlayerState owner = state.GetPlayer(evolvedUnit.OwnerPlayerId);
            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance ally = owner.BoardInternal[slot];
                if (ally != null && ally.InstanceId != evolvedUnit.InstanceId)
                {
                    EnqueueCardTriggers(state, ally, TriggerType.OnAllyEvolve, ally.IsEvolved);
                }
            }

            // 3. Opponent board OnEnemyEvolve (Slot 0 -> 4).
            PlayerState opponent = state.GetOpponent(evolvedUnit.OwnerPlayerId);
            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance enemy = opponent.BoardInternal[slot];
                if (enemy != null)
                {
                    EnqueueCardTriggers(state, enemy, TriggerType.OnEnemyEvolve, enemy.IsEvolved);
                }
            }
        }

        /// <summary>
        /// Executes exactly one FIFO wave of currently queued triggers followed by state-based death
        /// and win-condition checks. Returns true if a wave was processed and more triggers remain.
        /// Exposed for deterministic mid-stack <see cref="GameState.DeepClone()"/> verification.
        /// </summary>
        public bool StepOneWave(GameState state, List<GameEvent> events)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (events == null)
            {
                throw new ArgumentNullException(nameof(events));
            }

            if (state.MatchResult != MatchResult.Ongoing)
            {
                state.PendingTriggerQueueInternal.Clear();
                state.TriggerResolutionDepth = 0;
                return false;
            }

            List<QueuedTrigger> queue = state.PendingTriggerQueueInternal;
            if (queue.Count == 0)
            {
                RunStateBasedChecks(state, events);
                return queue.Count > 0 && state.MatchResult == MatchResult.Ongoing;
            }

            if (state.TriggerResolutionDepth >= MaxResolutionWaves)
            {
                events.Add(new TriggerDepthCapReachedEvent(MaxResolutionWaves));
                queue.Clear();
                state.TriggerResolutionDepth = 0;
                RunStateBasedChecks(state, events);
                return false;
            }

            state.TriggerResolutionDepth++;

            // Snapshot current wave in strict FIFO order; newly generated triggers append to the next wave.
            int waveCount = queue.Count;
            var waveSnapshot = new QueuedTrigger[waveCount];
            for (int i = 0; i < waveCount; i++)
            {
                waveSnapshot[i] = queue[i];
            }

            queue.RemoveRange(0, waveCount);

            for (int i = 0; i < waveCount; i++)
            {
                if (state.MatchResult != MatchResult.Ongoing)
                {
                    break;
                }

                _executor.ExecuteTrigger(state, waveSnapshot[i], this, events);
            }

            RunStateBasedChecks(state, events);

            if (queue.Count == 0 || state.MatchResult != MatchResult.Ongoing)
            {
                if (state.MatchResult != MatchResult.Ongoing)
                {
                    queue.Clear();
                }

                state.TriggerResolutionDepth = 0;
                return false;
            }

            return true;
        }

        /// <summary>
        /// Drains all pending trigger waves in FIFO order until empty, match ends, or the 64-wave cap is reached.
        /// </summary>
        public void Drain(GameState state, List<GameEvent> events)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (events == null)
            {
                throw new ArgumentNullException(nameof(events));
            }

            // Always run at least one state-based check even if the queue started empty (e.g., after combat damage).
            if (state.PendingTriggerQueueInternal.Count == 0)
            {
                RunStateBasedChecks(state, events);
            }

            while (state.MatchResult == MatchResult.Ongoing && state.PendingTriggerQueueInternal.Count > 0)
            {
                StepOneWave(state, events);
            }

            state.TriggerResolutionDepth = 0;
        }

        /// <summary>
        /// Executes deterministic state-based death checks (Active Player Slot 0..4, then Opponent Slot 0..4)
        /// and evaluates Leader HP win/draw conditions (GDD Sections 2.2 &amp; 7.2).
        /// </summary>
        public void RunStateBasedChecks(GameState state, List<GameEvent> events)
        {
            if (state.MatchResult != MatchResult.Ongoing)
            {
                return;
            }

            int activeId = state.ActivePlayerIndex;
            int inactiveId = 1 - activeId;

            SweepDeadBoardPermanents(state, state.GetPlayer(activeId), events);
            SweepDeadBoardPermanents(state, state.GetPlayer(inactiveId), events);

            EvaluateLeaderHealthWinCondition(state, events);
        }

        /// <summary>
        /// Destroys a specific permanent on board, moving it to Graveyard, incrementing SoulCount,
        /// emitting <see cref="CardDestroyedEvent"/>, and enqueueing its OnDeath trigger strictly from its active state.
        /// </summary>
        public void DestroyBoardPermanent(
            GameState state,
            PlayerState owner,
            CardInstance permanent,
            string reason,
            List<GameEvent> events)
        {
            int slot = permanent.BoardSlotIndex;
            if (slot < 0 || slot >= PlayerState.BoardCapacity || owner.BoardInternal[slot] != permanent)
            {
                return;
            }

            bool wasEvolved = permanent.IsEvolved;
            owner.BoardInternal[slot] = null;
            permanent.BoardSlotIndex = -1;
            permanent.CurrentZone = CardZone.Graveyard;
            permanent.MarkedForDestruction = false;
            owner.GraveyardInternal.Add(permanent);

            owner.SoulCount++;
            events.Add(new SoulChangedEvent(owner.PlayerId, owner.SoulCount, 1));
            events.Add(new CardDestroyedEvent(owner.PlayerId, permanent.InstanceId, permanent.Definition.CardId, slot, reason));

            // Spec Fix 3: Queue OnDeath strictly from CardData.GetState(wasEvolved).
            EnqueueCardTriggers(state, permanent, TriggerType.OnDeath, wasEvolved);
        }

        /// <summary>
        /// Evaluates simultaneous and single Leader HP &lt;= 0 win/draw conditions (GDD Section 2.2).
        /// </summary>
        public static void EvaluateLeaderHealthWinCondition(GameState state, List<GameEvent> events)
        {
            if (state.MatchResult != MatchResult.Ongoing)
            {
                return;
            }

            bool p0Dead = state.Player0.LeaderHealth <= 0;
            bool p1Dead = state.Player1.LeaderHealth <= 0;

            if (!p0Dead && !p1Dead)
            {
                return;
            }

            if (p0Dead && p1Dead)
            {
                state.MatchResult = MatchResult.Draw;
                state.CurrentPhase = TurnPhase.MatchOver;
                events.Add(new MatchEndedEvent(MatchResult.Draw, "Both Leaders reached <= 0 HP simultaneously."));
            }
            else if (p0Dead)
            {
                state.MatchResult = MatchResult.Player2Win;
                state.CurrentPhase = TurnPhase.MatchOver;
                events.Add(new MatchEndedEvent(MatchResult.Player2Win, "Player 1 Leader HP reached <= 0."));
            }
            else
            {
                state.MatchResult = MatchResult.Player1Win;
                state.CurrentPhase = TurnPhase.MatchOver;
                events.Add(new MatchEndedEvent(MatchResult.Player1Win, "Player 2 Leader HP reached <= 0."));
            }
        }

        private void SweepDeadBoardPermanents(GameState state, PlayerState owner, List<GameEvent> events)
        {
            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance permanent = owner.BoardInternal[slot];
                if (permanent == null)
                {
                    continue;
                }

                bool isDeadUnit = permanent.Definition.CardType == CardType.Unit
                    && (permanent.CurrentHealth <= 0 || permanent.MarkedForDestruction);
                bool isDeadRelic = permanent.Definition.CardType == CardType.Relic
                    && permanent.MarkedForDestruction;

                if (isDeadUnit || isDeadRelic)
                {
                    string reason = permanent.MarkedForDestruction ? "Destroyed" : "LethalDamage";
                    DestroyBoardPermanent(state, owner, permanent, reason, events);
                }
            }
        }
    }
}
