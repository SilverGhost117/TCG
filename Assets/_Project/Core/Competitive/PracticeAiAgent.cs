using System;
using System.Collections.Generic;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Rules;
using Aethercrown.Core.Simulation;

namespace Aethercrown.Core.Competitive
{
    /// <summary>
    /// Deterministic, pure C# AI opponent for the Practice vs. AI queue.
    /// Evaluates read-only <see cref="GameState"/> and selects legal <see cref="PlayerAction"/> commands
    /// with zero LINQ, zero System.Random, and zero floating-point math.
    /// </summary>
    public sealed class PracticeAiAgent
    {
        private readonly TurnPhaseMachine _machine;

        /// <summary>
        /// Initializes a new <see cref="PracticeAiAgent"/>.
        /// </summary>
        public PracticeAiAgent(TurnPhaseMachine machine = null)
        {
            _machine = machine ?? new TurnPhaseMachine();
        }

        /// <summary>
        /// Chooses the next legal <see cref="PlayerAction"/> for <paramref name="aiPlayerSlot"/> in <paramref name="state"/>.
        /// Returns null if no action is currently required from this seat.
        /// </summary>
        public PlayerAction DecideNextAction(GameState state, int aiPlayerSlot)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (state.MatchResult != MatchResult.Ongoing || state.CurrentPhase == TurnPhase.MatchOver)
            {
                return null;
            }

            PlayerState aiPlayer = state.GetPlayer(aiPlayerSlot);

            if (state.CurrentPhase == TurnPhase.Mulligan)
            {
                if (aiPlayer.HasSubmittedMulligan)
                {
                    return null;
                }

                // Mulligan away high-cost cards (> 3 Mana) to smooth opening curve.
                var replaceIds = new List<int>(3);
                for (int i = 0; i < aiPlayer.Hand.Count && replaceIds.Count < 3; i++)
                {
                    if (aiPlayer.Hand[i].CurrentManaCost > 3)
                    {
                        replaceIds.Add(aiPlayer.Hand[i].InstanceId);
                    }
                }

                return PlayerAction.SubmitMulligan(aiPlayerSlot, replaceIds);
            }

            if (state.CurrentPhase != TurnPhase.Main || state.ActivePlayerIndex != aiPlayerSlot)
            {
                return null;
            }

            // 1. Play highest-cost legal card in hand (deterministic tie-break: leftmost hand index).
            PlayerAction bestPlay = FindBestLegalPlay(state, aiPlayerSlot);
            if (bestPlay != null)
            {
                return bestPlay;
            }

            // 2. Spend 1 EP to evolve strongest un-evolved allied unit if unlocked and available.
            PlayerAction evolveAction = FindBestLegalEvolve(state, aiPlayerSlot);
            if (evolveAction != null)
            {
                return evolveAction;
            }

            // 3. Declare legal attacks (prefer killing enemy Ward/Units or attacking enemy Leader).
            PlayerAction attackAction = FindBestLegalAttack(state, aiPlayerSlot);
            if (attackAction != null)
            {
                return attackAction;
            }

            // 4. End turn when no profitable moves remain.
            return PlayerAction.EndTurn(aiPlayerSlot);
        }

        private PlayerAction FindBestLegalPlay(GameState state, int aiPlayerSlot)
        {
            PlayerState aiPlayer = state.GetPlayer(aiPlayerSlot);
            CardInstance bestCard = null;
            int bestScore = -1;

            for (int i = 0; i < aiPlayer.Hand.Count; i++)
            {
                CardInstance card = aiPlayer.Hand[i];
                PlayerAction candidate = PlayerAction.PlayCard(aiPlayerSlot, card.InstanceId);
                if (!_machine.ValidateAction(state, candidate).IsValid)
                {
                    continue;
                }

                int score = card.CurrentManaCost * 10 + (card.Definition.CardType == CardType.Unit ? 5 : 2);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestCard = card;
                }
            }

            return bestCard != null ? PlayerAction.PlayCard(aiPlayerSlot, bestCard.InstanceId) : null;
        }

        private PlayerAction FindBestLegalEvolve(GameState state, int aiPlayerSlot)
        {
            PlayerState aiPlayer = state.GetPlayer(aiPlayerSlot);
            CardInstance bestUnit = null;
            int bestScore = -1;

            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance unit = aiPlayer.Board[slot];
                if (unit == null)
                {
                    continue;
                }

                PlayerAction candidate = PlayerAction.EvolveUnit(aiPlayerSlot, unit.InstanceId);
                if (!_machine.ValidateAction(state, candidate).IsValid)
                {
                    continue;
                }

                int score = unit.CurrentAttack + unit.CurrentHealth + (unit.SummonedOnTurn == aiPlayer.TurnNumber ? 4 : 0);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestUnit = unit;
                }
            }

            return bestUnit != null ? PlayerAction.EvolveUnit(aiPlayerSlot, bestUnit.InstanceId) : null;
        }

        private PlayerAction FindBestLegalAttack(GameState state, int aiPlayerSlot)
        {
            PlayerState aiPlayer = state.GetPlayer(aiPlayerSlot);
            PlayerState opponent = state.GetOpponent(aiPlayerSlot);

            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance attacker = aiPlayer.Board[slot];
                if (attacker == null || attacker.Definition.CardType != CardType.Unit)
                {
                    continue;
                }

                // Prefer direct Leader attack when legal and lethal or no Ward blocks it.
                PlayerAction leaderAttack = PlayerAction.DeclareAttack(aiPlayerSlot, attacker.InstanceId, PlayerAction.NoTarget);
                if (_machine.ValidateAction(state, leaderAttack).IsValid)
                {
                    return leaderAttack;
                }

                // Otherwise pick first legal enemy unit target (Slot 0..4).
                for (int enemySlot = 0; enemySlot < PlayerState.BoardCapacity; enemySlot++)
                {
                    CardInstance defender = opponent.Board[enemySlot];
                    if (defender == null || defender.Definition.CardType != CardType.Unit)
                    {
                        continue;
                    }

                    PlayerAction unitAttack = PlayerAction.DeclareAttack(aiPlayerSlot, attacker.InstanceId, defender.InstanceId);
                    if (_machine.ValidateAction(state, unitAttack).IsValid)
                    {
                        return unitAttack;
                    }
                }
            }

            return null;
        }
    }
}
