using System;
using System.Collections.Generic;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Random;
using Aethercrown.Core.Simulation;

namespace Aethercrown.Core.Rules
{
    /// <summary>
    /// Deterministic match lifecycle and phase controller (GDD Sections 2.4, 2.5, 3, 4, and 7.2).
    /// Enforces Spec Fix 1 (Relic Countdown decrements before OnTurnStart), Spec Fix 2 (resolved target events),
    /// and Spec Fix 3 (Evolution script isolation via CardData.GetState(IsEvolved)).
    /// </summary>
    public sealed class TurnPhaseMachine
    {
        /// <summary>Gets the trigger stack owned by this machine.</summary>
        public EffectTriggerStack TriggerStack { get; }

        /// <summary>Gets the combat resolver owned by this machine.</summary>
        public CombatResolver CombatResolver { get; }

        /// <summary>Gets the DSL command executor owned by this machine.</summary>
        public EffectCommandExecutor CommandExecutor { get; }

        /// <summary>
        /// Initializes a new <see cref="TurnPhaseMachine"/> with default Core rule components.
        /// </summary>
        public TurnPhaseMachine()
        {
            CommandExecutor = new EffectCommandExecutor();
            TriggerStack = new EffectTriggerStack(CommandExecutor);
            CombatResolver = new CombatResolver();
        }

        /// <summary>
        /// Creates a new deterministic match from two decklists and a <paramref name="matchSeed"/>.
        /// Shuffles decks via Fisher-Yates, assigns P1/P2 EP pools &amp; unlock turns, and draws 3 opening cards each.
        /// </summary>
        public GameState CreateMatch(
            CardDatabase database,
            Faction player0Faction,
            IReadOnlyList<string> player0DeckIds,
            Faction player1Faction,
            IReadOnlyList<string> player1DeckIds,
            ulong matchSeed,
            out List<GameEvent> setupEvents,
            int? forcedFirstPlayerIndex = null,
            bool shuffleDecks = true)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            if (player0DeckIds == null)
            {
                throw new ArgumentNullException(nameof(player0DeckIds));
            }

            if (player1DeckIds == null)
            {
                throw new ArgumentNullException(nameof(player1DeckIds));
            }

            setupEvents = new List<GameEvent>(16);
            var rng = new Xoshiro256StarStarRandom(matchSeed);

            int firstPlayer = forcedFirstPlayerIndex.HasValue
                ? forcedFirstPlayerIndex.Value
                : rng.NextInt(0, 2);

            if (firstPlayer != 0 && firstPlayer != 1)
            {
                throw new ArgumentOutOfRangeException(nameof(forcedFirstPlayerIndex), "Forced first player must be 0 or 1.");
            }

            // GDD Section 4.1: Going First -> Turn 5 / 2 EP; Going Second -> Turn 4 / 3 EP.
            int p0MaxEp = firstPlayer == 0 ? 2 : 3;
            int p0Unlock = firstPlayer == 0 ? 5 : 4;
            int p1MaxEp = firstPlayer == 1 ? 2 : 3;
            int p1Unlock = firstPlayer == 1 ? 5 : 4;

            var p0 = new PlayerState(0, player0Faction, p0MaxEp, p0Unlock);
            var p1 = new PlayerState(1, player1Faction, p1MaxEp, p1Unlock);
            var state = new GameState(matchSeed, rng, database, p0, p1, firstPlayer);

            PopulateDeck(state, p0, player0DeckIds);
            PopulateDeck(state, p1, player1DeckIds);

            if (shuffleDecks)
            {
                DeterministicShuffle.Shuffle(p0.DeckInternal, state.Random);
                DeterministicShuffle.Shuffle(p1.DeckInternal, state.Random);
            }

            setupEvents.Add(new MatchStartedEvent(matchSeed, firstPlayer));
            setupEvents.Add(new PhaseChangedEvent(firstPlayer, TurnPhase.Mulligan));

            // GDD Section 2.4: Opening Draw of 3 cards each.
            EffectCommandExecutor.DrawCards(state, p0, 3, setupEvents);
            if (state.MatchResult == MatchResult.Ongoing)
            {
                EffectCommandExecutor.DrawCards(state, p1, 3, setupEvents);
            }

            return state;
        }

        /// <summary>
        /// Validates whether <paramref name="action"/> is legal in <paramref name="state"/> without mutating state.
        /// </summary>
        public ActionValidationResult ValidateAction(GameState state, PlayerAction action)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (action == null)
            {
                return ActionValidationResult.Invalid(ActionValidationErrorCode.InvalidAction, "Action cannot be null.");
            }

            if (action.PlayerId != 0 && action.PlayerId != 1)
            {
                return ActionValidationResult.Invalid(ActionValidationErrorCode.InvalidPlayerId, "PlayerId must be 0 or 1.");
            }

            if (state.MatchResult != MatchResult.Ongoing || state.CurrentPhase == TurnPhase.MatchOver)
            {
                return ActionValidationResult.Invalid(ActionValidationErrorCode.MatchAlreadyEnded, "Match has already ended.");
            }

            if (action.ActionType == PlayerActionType.Concede)
            {
                return ActionValidationResult.Valid();
            }

            if (action.ActionType == PlayerActionType.SubmitMulligan)
            {
                return ValidateMulligan(state, action);
            }

            if (state.CurrentPhase != TurnPhase.Main)
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.InvalidPhase,
                    "Action is only legal during MainPhase.");
            }

            if (action.PlayerId != state.ActivePlayerIndex)
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.NotActivePlayer,
                    "Only the active player can perform this action.");
            }

            switch (action.ActionType)
            {
                case PlayerActionType.PlayCard:
                    return ValidatePlayCard(state, action);

                case PlayerActionType.EvolveUnit:
                    return ValidateManualEvolve(state, action);

                case PlayerActionType.DeclareAttack:
                    return CombatResolver.ValidateAttack(state, action);

                case PlayerActionType.EndTurn:
                    return ActionValidationResult.Valid();

                default:
                    return ActionValidationResult.Invalid(ActionValidationErrorCode.InvalidAction, "Unknown action type.");
            }
        }

        /// <summary>
        /// Validates and executes <paramref name="action"/> without throwing on domain validation failures.
        /// </summary>
        public bool TryExecuteAction(
            GameState state,
            PlayerAction action,
            out ActionValidationResult validation,
            out List<GameEvent> events)
        {
            validation = ValidateAction(state, action);
            if (!validation.IsValid)
            {
                events = new List<GameEvent>(0);
                return false;
            }

            events = ExecuteValidatedAction(state, action);
            return true;
        }

        /// <summary>
        /// Validates and executes <paramref name="action"/>, returning the ordered <see cref="GameEvent"/> stream.
        /// Throws <see cref="InvalidOperationException"/> if <see cref="ValidateAction"/> fails.
        /// </summary>
        public List<GameEvent> ExecuteAction(GameState state, PlayerAction action)
        {
            ActionValidationResult validation = ValidateAction(state, action);
            if (!validation.IsValid)
            {
                throw new InvalidOperationException(validation.ToString());
            }

            return ExecuteValidatedAction(state, action);
        }

        private List<GameEvent> ExecuteValidatedAction(GameState state, PlayerAction action)
        {
            var events = new List<GameEvent>(16);

            switch (action.ActionType)
            {
                case PlayerActionType.Concede:
                    ExecuteConcede(state, action.PlayerId, events);
                    break;

                case PlayerActionType.SubmitMulligan:
                    ExecuteMulligan(state, action, events);
                    break;

                case PlayerActionType.PlayCard:
                    ExecutePlayCard(state, action, events);
                    break;

                case PlayerActionType.EvolveUnit:
                    ExecuteManualEvolve(state, action, events);
                    break;

                case PlayerActionType.DeclareAttack:
                    CombatResolver.ResolveAttack(state, action, TriggerStack, events);
                    break;

                case PlayerActionType.EndTurn:
                    ExecuteTurnEndAndAdvance(state, events);
                    break;
            }

            return events;
        }

        private static ActionValidationResult ValidateMulligan(GameState state, PlayerAction action)
        {
            if (state.CurrentPhase != TurnPhase.Mulligan)
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.InvalidPhase,
                    "Mulligan can only be submitted during the Mulligan phase.");
            }

            PlayerState player = state.GetPlayer(action.PlayerId);
            if (player.HasSubmittedMulligan)
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.MulliganAlreadySubmitted,
                    "Player has already submitted their mulligan.");
            }

            IReadOnlyList<int> selections = action.MulliganCardInstanceIds;
            if (selections.Count > 3)
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.InvalidMulliganSelection,
                    "Cannot mulligan more than 3 cards.");
            }

            for (int i = 0; i < selections.Count; i++)
            {
                int id = selections[i];
                if (player.FindCardInHand(id) == null)
                {
                    return ActionValidationResult.Invalid(
                        ActionValidationErrorCode.InvalidMulliganSelection,
                        "Selected mulligan card is not in the player's opening hand.");
                }

                for (int j = i + 1; j < selections.Count; j++)
                {
                    if (selections[j] == id)
                    {
                        return ActionValidationResult.Invalid(
                            ActionValidationErrorCode.InvalidMulliganSelection,
                            "Mulligan selection contains duplicate card InstanceIds.");
                    }
                }
            }

            return ActionValidationResult.Valid();
        }

        private static ActionValidationResult ValidatePlayCard(GameState state, PlayerAction action)
        {
            PlayerState player = state.GetPlayer(action.PlayerId);
            CardInstance card = player.FindCardInHand(action.SourceInstanceId);
            if (card == null)
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.CardNotInHand,
                    "Specified card is not in the active player's hand.");
            }

            if (card.CurrentManaCost > player.CurrentMana)
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.InsufficientMana,
                    "Insufficient Mana to play this card.");
            }

            if ((card.Definition.CardType == CardType.Unit || card.Definition.CardType == CardType.Relic)
                && !player.HasEmptyBoardSlot())
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.BoardFull,
                    "Cannot manually play a Unit or Relic onto a full 5-slot board.");
            }

            return ActionValidationResult.Valid();
        }

        private static ActionValidationResult ValidateManualEvolve(GameState state, PlayerAction action)
        {
            PlayerState player = state.GetPlayer(action.PlayerId);
            if (player.TurnNumber < player.EvoUnlockTurn)
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.EvolutionLocked,
                    "Manual Evolution is not unlocked yet on this turn.");
            }

            if (player.CurrentEP < 1)
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.InsufficientEP,
                    "Player has no Evolution Points remaining.");
            }

            if (player.HasManuallyEvolvedThisTurn)
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.ManualEvolveAlreadyUsed,
                    "Player has already performed a manual Evolution this turn.");
            }

            CardInstance unit = player.FindCardOnBoard(action.SourceInstanceId);
            if (unit == null || unit.Definition.CardType != CardType.Unit)
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.UnitNotOnBoard,
                    "Target unit is not on the active player's board.");
            }

            if (unit.IsEvolved)
            {
                return ActionValidationResult.Invalid(
                    ActionValidationErrorCode.AlreadyEvolved,
                    "An Evolved unit cannot be evolved a second time.");
            }

            return ActionValidationResult.Valid();
        }

        private static void ExecuteConcede(GameState state, int concedingPlayerId, List<GameEvent> events)
        {
            state.MatchResult = concedingPlayerId == 0 ? MatchResult.Player2Win : MatchResult.Player1Win;
            state.CurrentPhase = TurnPhase.MatchOver;
            state.PendingTriggerQueueInternal.Clear();
            events.Add(new MatchEndedEvent(
                state.MatchResult,
                concedingPlayerId == 0 ? "Player 1 conceded." : "Player 2 conceded."));
        }

        private void ExecuteMulligan(GameState state, PlayerAction action, List<GameEvent> events)
        {
            PlayerState player = state.GetPlayer(action.PlayerId);
            IReadOnlyList<int> selections = action.MulliganCardInstanceIds;
            var setAside = new List<CardInstance>(selections.Count);
            var replacedIds = new int[selections.Count];
            var drawnIds = new int[selections.Count];

            // GDD Section 2.4: Set aside replaced cards, draw replacements first, then shuffle set-aside back.
            for (int i = 0; i < selections.Count; i++)
            {
                CardInstance card = player.FindCardInHand(selections[i]);
                player.HandInternal.Remove(card);
                setAside.Add(card);
                replacedIds[i] = card.InstanceId;
            }

            int actualDrawn = 0;
            for (int i = 0; i < setAside.Count; i++)
            {
                if (player.DeckInternal.Count == 0)
                {
                    break;
                }

                CardInstance replacement = player.DeckInternal[0];
                player.DeckInternal.RemoveAt(0);
                replacement.CurrentZone = CardZone.Hand;
                player.HandInternal.Add(replacement);
                drawnIds[actualDrawn] = replacement.InstanceId;
                actualDrawn++;
            }

            if (actualDrawn < drawnIds.Length)
            {
                var trimmed = new int[actualDrawn];
                for (int i = 0; i < actualDrawn; i++)
                {
                    trimmed[i] = drawnIds[i];
                }

                drawnIds = trimmed;
            }

            for (int i = 0; i < setAside.Count; i++)
            {
                setAside[i].CurrentZone = CardZone.Deck;
                player.DeckInternal.Add(setAside[i]);
            }

            if (setAside.Count > 0)
            {
                DeterministicShuffle.Shuffle(player.DeckInternal, state.Random);
            }

            player.HasSubmittedMulligan = true;
            events.Add(new MulliganResolvedEvent(player.PlayerId, replacedIds, drawnIds));

            if (state.Player0.HasSubmittedMulligan && state.Player1.HasSubmittedMulligan)
            {
                state.ActivePlayerIndex = state.FirstPlayerIndex;
                BeginTurn(state, events);
            }
        }

        private void ExecutePlayCard(GameState state, PlayerAction action, List<GameEvent> events)
        {
            PlayerState player = state.GetPlayer(action.PlayerId);
            CardInstance card = player.FindCardInHand(action.SourceInstanceId);

            int manaPaid = card.CurrentManaCost;
            player.CurrentMana -= manaPaid;
            events.Add(new ManaChangedEvent(player.PlayerId, player.CurrentMana, player.MaxMana));

            int priorCardsPlayed = player.CardsPlayedThisTurn;
            player.HandInternal.Remove(card);

            int boardSlot = -1;
            if (card.Definition.CardType == CardType.Unit || card.Definition.CardType == CardType.Relic)
            {
                boardSlot = player.FindFirstEmptyBoardSlot();
                card.CurrentZone = CardZone.Board;
                card.BoardSlotIndex = boardSlot;
                card.SummonedOnTurn = player.TurnNumber;
                player.BoardInternal[boardSlot] = card;

                if (card.Definition.CardType == CardType.Unit)
                {
                    player.TotalUnitsSummoned++;
                }

                events.Add(new CardPlayedEvent(player.PlayerId, card.InstanceId, card.Definition.CardId, manaPaid, boardSlot));
                events.Add(new CardSummonedEvent(player.PlayerId, card.InstanceId, card.Definition.CardId, boardSlot));

                TriggerStack.EnqueueCardTriggers(
                    state,
                    card,
                    TriggerType.OnPlay,
                    card.IsEvolved,
                    action.PrimaryTargetInstanceId,
                    action.SecondaryTargetInstanceId,
                    action.DiscardCardInstanceId,
                    priorCardsPlayed,
                    action.SpendSoulChoice);

                TriggerStack.EnqueueCardTriggers(state, card, TriggerType.OnSummon, card.IsEvolved);
            }
            else
            {
                // Spell: emit CardPlayed, trigger automatic Attune pulse on remaining hand cards (GDD Section 6),
                // enqueue OnPlay and OnSpellCast triggers.
                events.Add(new CardPlayedEvent(player.PlayerId, card.InstanceId, card.Definition.CardId, manaPaid, -1));
                EffectCommandExecutor.ApplyAttunePulse(player, 1, events);

                TriggerStack.EnqueueCardTriggers(
                    state,
                    card,
                    TriggerType.OnPlay,
                    false,
                    action.PrimaryTargetInstanceId,
                    action.SecondaryTargetInstanceId,
                    action.DiscardCardInstanceId,
                    priorCardsPlayed,
                    action.SpendSoulChoice);

                for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
                {
                    CardInstance permanent = player.BoardInternal[slot];
                    if (permanent != null)
                    {
                        TriggerStack.EnqueueCardTriggers(state, permanent, TriggerType.OnSpellCast, permanent.IsEvolved);
                    }
                }
            }

            player.CardsPlayedThisTurn++;
            TriggerStack.Drain(state, events);

            // Move resolved Spell to Graveyard and increment SoulCount (GDD Section 2.3).
            if (card.Definition.CardType == CardType.Spell && card.CurrentZone != CardZone.Graveyard)
            {
                card.CurrentZone = CardZone.Graveyard;
                card.BoardSlotIndex = -1;
                player.GraveyardInternal.Add(card);
                player.SoulCount++;
                events.Add(new SoulChangedEvent(player.PlayerId, player.SoulCount, 1));
            }
        }

        private void ExecuteManualEvolve(GameState state, PlayerAction action, List<GameEvent> events)
        {
            PlayerState player = state.GetPlayer(action.PlayerId);
            CardInstance unit = player.FindCardOnBoard(action.SourceInstanceId);

            // GDD Section 4.4 steps 2-7 executed atomically.
            player.CurrentEP -= 1;
            player.HasManuallyEvolvedThisTurn = true;
            events.Add(new EvolutionPointsChangedEvent(player.PlayerId, player.CurrentEP, player.MaxEP));

            unit.ApplyEvolution();
            events.Add(new UnitEvolvedEvent(
                player.PlayerId,
                unit.InstanceId,
                unit.Definition.CardId,
                true,
                unit.CurrentAttack,
                unit.CurrentHealth,
                unit.MaxHealth,
                unit.ActiveKeywords));

            TriggerStack.EnqueueEvolutionWave(
                state,
                unit,
                action.PrimaryTargetInstanceId,
                action.SecondaryTargetInstanceId,
                action.SpendSoulChoice);
            TriggerStack.Drain(state, events);
        }

        private void ExecuteTurnEndAndAdvance(GameState state, List<GameEvent> events)
        {
            PlayerState activePlayer = state.ActivePlayer;
            state.CurrentPhase = TurnPhase.TurnEnd;
            events.Add(new PhaseChangedEvent(activePlayer.PlayerId, TurnPhase.TurnEnd));

            // 1. Resolve active player's OnTurnEnd triggers (Slot 0 -> 4).
            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance permanent = activePlayer.BoardInternal[slot];
                if (permanent != null)
                {
                    TriggerStack.EnqueueCardTriggers(state, permanent, TriggerType.OnTurnEnd, permanent.IsEvolved);
                }
            }

            TriggerStack.Drain(state, events);
            if (state.MatchResult != MatchResult.Ongoing)
            {
                return;
            }

            // 2. Expire "Until end of turn" modifiers on both boards.
            ExpireModifiersOnBoard(state.Player0);
            ExpireModifiersOnBoard(state.Player1);

            // 3. Clear unspent CurrentMana (GDD Section 3: no carryover).
            if (activePlayer.CurrentMana != 0)
            {
                activePlayer.CurrentMana = 0;
                events.Add(new ManaChangedEvent(activePlayer.PlayerId, 0, activePlayer.MaxMana));
            }

            // 4. Final state-based check and transition to opponent.
            TriggerStack.Drain(state, events);
            if (state.MatchResult != MatchResult.Ongoing)
            {
                return;
            }

            state.ActivePlayerIndex = 1 - state.ActivePlayerIndex;
            BeginTurn(state, events);
        }

        /// <summary>
        /// Executes TurnStartPhase -&gt; ManaPhase -&gt; DrawPhase -&gt; MainPhase for <see cref="GameState.ActivePlayer"/>.
        /// </summary>
        public void BeginTurn(GameState state, List<GameEvent> events)
        {
            if (state.MatchResult != MatchResult.Ongoing)
            {
                return;
            }

            PlayerState player = state.ActivePlayer;

            // ===== 1. TurnStartPhase =====
            state.CurrentPhase = TurnPhase.TurnStart;
            player.TurnNumber++;
            state.GlobalTurnCount++;
            player.HasManuallyEvolvedThisTurn = false;
            player.CardsPlayedThisTurn = 0;

            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance unit = player.BoardInternal[slot];
                if (unit != null)
                {
                    unit.AttacksUsedThisTurn = 0;
                }
            }

            events.Add(new PhaseChangedEvent(player.PlayerId, TurnPhase.TurnStart));
            events.Add(new TurnStartedEvent(player.PlayerId, player.TurnNumber, state.GlobalTurnCount));

            // SPEC FIX 1 (MANDATORY):
            // Decrement active Countdown Relics' CurrentHealth by 1 BEFORE scanning OnTurnStart.
            // If CurrentHealth <= 0, destroy the Relic and queue OnDeath without firing OnTurnStart;
            // otherwise resolve OnTurnStart on surviving Relics.
            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance relic = player.BoardInternal[slot];
                if (relic != null
                    && relic.Definition.CardType == CardType.Relic
                    && relic.HasKeyword(KeywordMask.Countdown))
                {
                    relic.CurrentHealth -= 1;
                    events.Add(new RelicCountdownTickedEvent(relic.InstanceId, relic.CurrentHealth));

                    if (relic.CurrentHealth <= 0)
                    {
                        TriggerStack.DestroyBoardPermanent(state, player, relic, "CountdownExpired", events);
                    }
                }
            }

            // Scan surviving permanents left-to-right (Slot 0 -> 4) for OnTurnStart.
            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance surviving = player.BoardInternal[slot];
                if (surviving != null)
                {
                    TriggerStack.EnqueueCardTriggers(state, surviving, TriggerType.OnTurnStart, surviving.IsEvolved);
                }
            }

            TriggerStack.Drain(state, events);
            if (state.MatchResult != MatchResult.Ongoing)
            {
                return;
            }

            // ===== 2. ManaPhase =====
            state.CurrentPhase = TurnPhase.Mana;
            events.Add(new PhaseChangedEvent(player.PlayerId, TurnPhase.Mana));

            if (player.MaxMana < PlayerState.HardMaxMana)
            {
                player.MaxMana++;
            }

            player.CurrentMana = player.MaxMana;
            events.Add(new ManaChangedEvent(player.PlayerId, player.CurrentMana, player.MaxMana));

            // ===== 3. DrawPhase =====
            state.CurrentPhase = TurnPhase.Draw;
            events.Add(new PhaseChangedEvent(player.PlayerId, TurnPhase.Draw));

            // GDD Section 2.4: Going-second player draws 2 cards on Turn 1; all other turns draw 1.
            int drawCount = (player.PlayerId != state.FirstPlayerIndex && player.TurnNumber == 1) ? 2 : 1;
            EffectCommandExecutor.DrawCards(state, player, drawCount, events);
            if (state.MatchResult != MatchResult.Ongoing)
            {
                return;
            }

            TriggerStack.Drain(state, events);
            if (state.MatchResult != MatchResult.Ongoing)
            {
                return;
            }

            // ===== 4. MainPhase =====
            state.CurrentPhase = TurnPhase.Main;
            events.Add(new PhaseChangedEvent(player.PlayerId, TurnPhase.Main));
        }

        private static void PopulateDeck(GameState state, PlayerState player, IReadOnlyList<string> deckIds)
        {
            for (int i = 0; i < deckIds.Count; i++)
            {
                CardData cardDef = state.CardDatabase.GetCard(deckIds[i]);
                CardInstance instance = state.CreateCardInstance(player.PlayerId, cardDef, CardZone.Deck);
                player.DeckInternal.Add(instance);
            }
        }

        private static void ExpireModifiersOnBoard(PlayerState player)
        {
            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance permanent = player.BoardInternal[slot];
                if (permanent != null)
                {
                    permanent.ExpireEndOfTurnModifiers();
                }
            }
        }
    }
}
