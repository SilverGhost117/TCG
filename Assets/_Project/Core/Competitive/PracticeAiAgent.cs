using System;
using System.Collections.Generic;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Rules;
using Aethercrown.Core.Simulation;

namespace Aethercrown.Core.Competitive
{
    /// <summary>
    /// Deterministic 1-ply heuristic AI opponent for Practice vs. AI aligned with Tools/BalanceSim.
    /// Evaluates every legal action by executing it on <see cref="GameState.DeepClone()"/> and scoring
    /// the resulting board/hand/mana/EP/keyword state using pure 100x-scaled integer math
    /// (zero floating-point math, zero System.Linq, zero System.Random).
    /// </summary>
    public sealed class PracticeAiAgent
    {
        private const int TerminalWinScore = 1000000;
        private const int TerminalLossScore = -1000000;
        private const int HoldWorseThreshold = 250; // Equivalent to -2.5 in BalanceSim scale

        private readonly TurnPhaseMachine _machine;

        /// <summary>
        /// Initializes a new <see cref="PracticeAiAgent"/>.
        /// </summary>
        public PracticeAiAgent(TurnPhaseMachine machine = null)
        {
            _machine = machine ?? new TurnPhaseMachine();
        }

        /// <summary>
        /// Builds the canonical 40-card starter deck recipe for <paramref name="faction"/> matching Tools/BalanceSim
        /// (3x each of the faction's 10 collectible cards + fixed 10-card Neutral package).
        /// </summary>
        public static List<string> BuildStarterDeck(CardDatabase db, Faction faction)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            var deck = new List<string>(40);
            IReadOnlyList<CardData> factionCards = db.GetByFaction(faction, includeTokens: false);
            for (int i = 0; i < factionCards.Count && deck.Count < 30; i++)
            {
                for (int copy = 0; copy < 3 && deck.Count < 30; copy++)
                {
                    deck.Add(factionCards[i].CardId);
                }
            }

            string[] neutralPackage =
            {
                "NEU_001", "NEU_001", "NEU_002", "NEU_002", "NEU_003",
                "NEU_003", "NEU_004", "NEU_005", "NEU_006", "NEU_007"
            };

            for (int i = 0; i < neutralPackage.Length && deck.Count < 40; i++)
            {
                if (db.Contains(neutralPackage[i]))
                {
                    deck.Add(neutralPackage[i]);
                }
            }

            if (deck.Count < 40)
            {
                IReadOnlyList<CardData> neutralCards = db.GetByFaction(Faction.Neutral, includeTokens: false);
                for (int i = 0; i < neutralCards.Count && deck.Count < 40; i++)
                {
                    deck.Add(neutralCards[i].CardId);
                }
            }

            return deck;
        }

        /// <summary>
        /// Chooses the highest-scoring legal <see cref="PlayerAction"/> for <paramref name="aiPlayerSlot"/>
        /// using 1-ply lookahead on <see cref="GameState.DeepClone()"/>.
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

                // Aligned with BalanceSim: replace cards costing >= 5 to protect early mana curve.
                var replaceIds = new List<int>(3);
                for (int i = 0; i < aiPlayer.Hand.Count && replaceIds.Count < 3; i++)
                {
                    if (aiPlayer.Hand[i].Definition.ManaCost >= 5)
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

            int baselineScore = EvaluatePosition(state, aiPlayerSlot);
            PlayerAction bestAction = PlayerAction.EndTurn(aiPlayerSlot);
            int bestScore = EvaluateAfterAction(state, bestAction, aiPlayerSlot)
                - aiPlayer.CurrentMana * 35; // Penalize leaving unspent mana on the table

            List<PlayerAction> candidates = GenerateCandidateActions(state, aiPlayerSlot);
            for (int i = 0; i < candidates.Count; i++)
            {
                PlayerAction candidate = candidates[i];
                int score = EvaluateAfterAction(state, candidate, aiPlayerSlot);

                // Small deterministic tie-breakers favoring proactive lines (aligned with BalanceSim).
                if (candidate.ActionType == PlayerActionType.PlayCard)
                {
                    score += 5;
                }
                else if (candidate.ActionType == PlayerActionType.EvolveUnit)
                {
                    score += 4;
                }
                else if (candidate.ActionType == PlayerActionType.DeclareAttack)
                {
                    score += 30;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestAction = candidate;
                }
            }

            // Hold clearly losing plays (e.g., AoE into empty board or wasted heal/removal).
            if (bestAction.ActionType != PlayerActionType.EndTurn && bestScore < baselineScore - HoldWorseThreshold)
            {
                return PlayerAction.EndTurn(aiPlayerSlot);
            }

            return bestAction;
        }

        /// <summary>
        /// Evaluates a <see cref="GameState"/> from <paramref name="playerSlot"/>'s perspective
        /// using 100x-scaled integer weights matching Tools/BalanceSim (mana curve, Ward/Bane/Barrier,
        /// Evolve tempo, and board lethal threats).
        /// </summary>
        public static int EvaluatePosition(GameState state, int playerSlot)
        {
            if (state.MatchResult != MatchResult.Ongoing)
            {
                if (state.MatchResult == MatchResult.Draw)
                {
                    return 0;
                }

                int winnerSlot = state.MatchResult == MatchResult.Player1Win ? 0 : 1;
                return winnerSlot == playerSlot ? TerminalWinScore : TerminalLossScore;
            }

            PlayerState mine = state.GetPlayer(playerSlot);
            PlayerState theirs = state.GetOpponent(playerSlot);

            int score = 0;
            score += (mine.LeaderHealth - theirs.LeaderHealth) * 300;
            score += EvaluateBoard(mine) - EvaluateBoard(theirs);
            score += (mine.Hand.Count - theirs.Hand.Count) * 160;
            score += (mine.Deck.Count - theirs.Deck.Count) * 5;
            score += (mine.MaxMana - theirs.MaxMana) * 150;
            score += (mine.CurrentEP - theirs.CurrentEP) * 100;
            score += (mine.SoulCount - theirs.SoulCount) * 30;

            int enemyBoardAttack = 0;
            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance enemy = theirs.Board[slot];
                if (enemy != null && enemy.Definition.CardType == CardType.Unit)
                {
                    enemyBoardAttack += enemy.CurrentAttack;
                }
            }

            int myBoardAttack = 0;
            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance ally = mine.Board[slot];
                if (ally != null && ally.Definition.CardType == CardType.Unit)
                {
                    myBoardAttack += ally.CurrentAttack;
                }
            }

            if (enemyBoardAttack >= mine.LeaderHealth)
            {
                score -= 1500; // Respect enemy lethal on board
            }

            if (myBoardAttack >= theirs.LeaderHealth)
            {
                score += 600; // Threaten lethal on board
            }

            return score;
        }

        private int EvaluateAfterAction(GameState state, PlayerAction action, int playerSlot)
        {
            GameState clone = state.DeepClone();
            _machine.ExecuteAction(clone, action);
            return EvaluatePosition(clone, playerSlot);
        }

        private static int EvaluateBoard(PlayerState player)
        {
            int total = 0;
            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance card = player.Board[slot];
                if (card == null)
                {
                    continue;
                }

                if (card.Definition.CardType == CardType.Relic)
                {
                    total += 200 + card.CurrentHealth * 50;
                    continue;
                }

                total += card.CurrentAttack * 110 + card.CurrentHealth * 100;
                if (card.HasKeyword(KeywordMask.Ward)) total += 150;
                if (card.HasKeyword(KeywordMask.Barrier)) total += 120;
                if (card.HasKeyword(KeywordMask.Bane)) total += 150;
                if (card.HasKeyword(KeywordMask.Drain)) total += 100;
                if (card.HasKeyword(KeywordMask.Haste)) total += 100;
                if (card.HasKeyword(KeywordMask.Rush)) total += 70;
                if (card.HasKeyword(KeywordMask.Stealth)) total += 100;
                if (card.IsEvolved) total += 100;
            }

            return total;
        }

        private List<PlayerAction> GenerateCandidateActions(GameState state, int me)
        {
            PlayerState mine = state.GetPlayer(me);
            PlayerState theirs = state.GetOpponent(me);
            var actions = new List<PlayerAction>(24);

            // 1. PlayCard candidates with smart target & discard variants
            for (int i = 0; i < mine.Hand.Count; i++)
            {
                CardInstance card = mine.Hand[i];
                if (card.CurrentManaCost > mine.CurrentMana)
                {
                    continue;
                }

                IReadOnlyList<string> baseScripts = card.Definition.BaseEffectScripts;
                int discardId = PlayerAction.NoTarget;
                if (ContainsScriptToken(baseScripts, "Discard("))
                {
                    discardId = SelectBestDiscardCardId(mine, card.InstanceId);
                    if (discardId == PlayerAction.NoTarget)
                    {
                        continue; // Discard gate cannot be paid
                    }
                }

                List<int> primaryTargets = new List<int>(3);
                List<int> secondaryTargets = new List<int>(3);
                BuildTargetVariants(baseScripts, state, me, card.InstanceId, primaryTargets, secondaryTargets);
                bool canOptionallySpendSoul = EffectCommandExecutor.TryGetOptionalSpendSoulCost(
                    card.Definition,
                    TriggerType.OnPlay,
                    false,
                    out int playSoulCost) && mine.SoulCount >= playSoulCost;

                for (int t = 0; t < primaryTargets.Count; t++)
                {
                    PlayerAction play = PlayerAction.PlayCard(me, card.InstanceId, primaryTargets[t], secondaryTargets[t], discardId, spendSoulChoice: true);
                    if (_machine.ValidateAction(state, play).IsValid)
                    {
                        actions.Add(play);
                    }

                    if (canOptionallySpendSoul)
                    {
                        PlayerAction skipSoulPlay = PlayerAction.PlayCard(me, card.InstanceId, primaryTargets[t], secondaryTargets[t], discardId, spendSoulChoice: false);
                        if (_machine.ValidateAction(state, skipSoulPlay).IsValid)
                        {
                            actions.Add(skipSoulPlay);
                        }
                    }
                }
            }

            // 2. Manual EvolveUnit candidates with smart OnEvolve target variants
            if (mine.TurnNumber >= mine.EvoUnlockTurn && mine.CurrentEP >= 1 && !mine.HasManuallyEvolvedThisTurn)
            {
                for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
                {
                    CardInstance unit = mine.Board[slot];
                    if (unit == null || unit.Definition.CardType != CardType.Unit || unit.IsEvolved)
                    {
                        continue;
                    }

                    IReadOnlyList<string> evoScripts = unit.Definition.EvoEffectScripts;
                    List<int> primaryTargets = new List<int>(3);
                    List<int> secondaryTargets = new List<int>(3);
                    BuildTargetVariants(evoScripts, state, me, unit.InstanceId, primaryTargets, secondaryTargets);
                    bool canOptionallySpendSoul = EffectCommandExecutor.TryGetOptionalSpendSoulCost(
                        unit.Definition,
                        TriggerType.OnEvolve,
                        true,
                        out int evoSoulCost) && mine.SoulCount >= evoSoulCost;

                    for (int t = 0; t < primaryTargets.Count; t++)
                    {
                        PlayerAction evo = PlayerAction.EvolveUnit(me, unit.InstanceId, primaryTargets[t], secondaryTargets[t], spendSoulChoice: true);
                        if (_machine.ValidateAction(state, evo).IsValid)
                        {
                            actions.Add(evo);
                        }

                        if (canOptionallySpendSoul)
                        {
                            PlayerAction skipSoulEvo = PlayerAction.EvolveUnit(me, unit.InstanceId, primaryTargets[t], secondaryTargets[t], spendSoulChoice: false);
                            if (_machine.ValidateAction(state, skipSoulEvo).IsValid)
                            {
                                actions.Add(skipSoulEvo);
                            }
                        }
                    }
                }
            }

            // 3. DeclareAttack candidates: every ready unit into Leader or enemy Units
            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance unit = mine.Board[slot];
                if (unit == null || unit.Definition.CardType != CardType.Unit)
                {
                    continue;
                }

                PlayerAction face = PlayerAction.DeclareAttack(me, unit.InstanceId, PlayerAction.NoTarget);
                if (_machine.ValidateAction(state, face).IsValid)
                {
                    actions.Add(face);
                }

                for (int enemySlot = 0; enemySlot < PlayerState.BoardCapacity; enemySlot++)
                {
                    CardInstance enemy = theirs.Board[enemySlot];
                    if (enemy == null || enemy.Definition.CardType != CardType.Unit)
                    {
                        continue;
                    }

                    PlayerAction trade = PlayerAction.DeclareAttack(me, unit.InstanceId, enemy.InstanceId);
                    if (_machine.ValidateAction(state, trade).IsValid)
                    {
                        actions.Add(trade);
                    }
                }
            }

            return actions;
        }

        private static void BuildTargetVariants(
            IReadOnlyList<string> scripts,
            GameState state,
            int me,
            int sourceId,
            List<int> primaryTargets,
            List<int> secondaryTargets)
        {
            PlayerState mine = state.GetPlayer(me);
            PlayerState theirs = state.GetOpponent(me);

            bool wantsEnemyUnit = ContainsScriptToken(scripts, "DamageUnit(")
                || ContainsScriptToken(scripts, "DestroyUnit(")
                || ContainsScriptToken(scripts, "BounceEnemy(");
            bool wantsAlly = ContainsScriptToken(scripts, "BuffAlly(")
                || ContainsScriptToken(scripts, "BounceAlly(")
                || ContainsScriptToken(scripts, "HealUnit(");
            bool wantsEvolve = ContainsScriptToken(scripts, "EvolveAlly(");
            bool wantsRelic = ContainsScriptToken(scripts, "DestroyRelic(");

            if (wantsEnemyUnit)
            {
                List<CardInstance> enemies = CollectUnitsSortedByThreat(theirs, excludeStealth: true);
                if (enemies.Count == 0)
                {
                    primaryTargets.Add(PlayerAction.NoTarget);
                    secondaryTargets.Add(PlayerAction.NoTarget);
                    return;
                }

                int maxCount = enemies.Count < 3 ? enemies.Count : 3;
                for (int i = 0; i < maxCount; i++)
                {
                    int sec = enemies.Count > 1
                        ? enemies[(i + 1) % enemies.Count].InstanceId
                        : enemies[i].InstanceId;
                    primaryTargets.Add(enemies[i].InstanceId);
                    secondaryTargets.Add(sec);
                }

                return;
            }

            if (wantsAlly || wantsEvolve)
            {
                List<CardInstance> allies = CollectUnitsSortedByThreat(mine, excludeStealth: false);
                int added = 0;
                for (int i = 0; i < allies.Count; i++)
                {
                    CardInstance ally = allies[i];
                    if (ally.InstanceId == sourceId)
                    {
                        continue;
                    }

                    if (wantsEvolve && ally.IsEvolved)
                    {
                        continue;
                    }

                    primaryTargets.Add(ally.InstanceId);
                    secondaryTargets.Add(ally.InstanceId);
                    added++;
                    if (added >= 2)
                    {
                        break;
                    }
                }

                if (added == 0)
                {
                    primaryTargets.Add(PlayerAction.NoTarget);
                    secondaryTargets.Add(PlayerAction.NoTarget);
                }

                return;
            }

            if (wantsRelic)
            {
                int targetRelic = PlayerAction.NoTarget;
                for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
                {
                    CardInstance c = theirs.Board[slot];
                    if (c != null && c.Definition.CardType == CardType.Relic)
                    {
                        targetRelic = c.InstanceId;
                        break;
                    }
                }

                primaryTargets.Add(targetRelic);
                secondaryTargets.Add(PlayerAction.NoTarget);
                return;
            }

            primaryTargets.Add(PlayerAction.NoTarget);
            secondaryTargets.Add(PlayerAction.NoTarget);
        }

        private static List<CardInstance> CollectUnitsSortedByThreat(PlayerState player, bool excludeStealth)
        {
            var list = new List<CardInstance>(PlayerState.BoardCapacity);
            for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
            {
                CardInstance c = player.Board[slot];
                if (c == null || c.Definition.CardType != CardType.Unit)
                {
                    continue;
                }

                if (excludeStealth && c.HasKeyword(KeywordMask.Stealth))
                {
                    continue;
                }

                list.Add(c);
            }

            // Simple deterministic insertion sort by descending threat (Atk + HP + Ward/Bane bonus).
            for (int i = 1; i < list.Count; i++)
            {
                CardInstance key = list[i];
                int keyScore = UnitThreatScore(key);
                int j = i - 1;
                while (j >= 0 && UnitThreatScore(list[j]) < keyScore)
                {
                    list[j + 1] = list[j];
                    j--;
                }

                list[j + 1] = key;
            }

            return list;
        }

        private static int UnitThreatScore(CardInstance c)
        {
            int s = c.CurrentAttack + c.CurrentHealth;
            if (c.HasKeyword(KeywordMask.Ward)) s += 2;
            if (c.HasKeyword(KeywordMask.Bane)) s += 2;
            if (c.HasKeyword(KeywordMask.Barrier)) s += 1;
            return s;
        }

        private static int SelectBestDiscardCardId(PlayerState mine, int playedInstanceId)
        {
            int bestId = PlayerAction.NoTarget;
            int bestCost = -1;
            for (int i = 0; i < mine.Hand.Count; i++)
            {
                CardInstance c = mine.Hand[i];
                if (c.InstanceId == playedInstanceId)
                {
                    continue;
                }

                if (c.Definition.ManaCost > bestCost)
                {
                    bestCost = c.Definition.ManaCost;
                    bestId = c.InstanceId;
                }
            }

            return bestId;
        }

        private static bool ContainsScriptToken(IReadOnlyList<string> scripts, string token)
        {
            if (scripts == null)
            {
                return false;
            }

            for (int i = 0; i < scripts.Count; i++)
            {
                if (scripts[i].IndexOf(token, StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
