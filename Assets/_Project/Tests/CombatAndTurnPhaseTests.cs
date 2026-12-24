using System;
using System.Collections.Generic;
using System.Linq;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Rules;
using Aethercrown.Core.Simulation;
using NUnit.Framework;

namespace Aethercrown.Tests
{
    [TestFixture]
    public sealed class CombatAndTurnPhaseTests
    {
        private CardDatabase _db;
        private TurnPhaseMachine _machine;

        [SetUp]
        public void SetUp()
        {
            _db = TestDatabaseHelper.LoadMasterCardDatabase();
            _machine = new TurnPhaseMachine();
        }

        [Test]
        public void OpeningHandMulligan_AndTurn1DrawCompensation_FollowsGddSection24()
        {
            List<string> deckP0 = TestDatabaseHelper.Build40CardDeck(_db, Faction.Solara);
            List<string> deckP1 = TestDatabaseHelper.Build40CardDeck(_db, Faction.Umbral);

            GameState state = _machine.CreateMatch(_db, Faction.Solara, deckP0, Faction.Umbral, deckP1, 1111UL, out _, forcedFirstPlayerIndex: 0);
            Assert.AreEqual(TurnPhase.Mulligan, state.CurrentPhase);
            Assert.AreEqual(3, state.Player0.Hand.Count);
            Assert.AreEqual(3, state.Player1.Hand.Count);

            // P0 replaces all 3 opening cards; cannot redraw exact same InstanceIds immediately.
            int[] p0Replaced = { state.Player0.Hand[0].InstanceId, state.Player0.Hand[1].InstanceId, state.Player0.Hand[2].InstanceId };
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, p0Replaced));

            for (int i = 0; i < state.Player0.Hand.Count; i++)
            {
                Assert.IsFalse(p0Replaced.Contains(state.Player0.Hand[i].InstanceId));
            }

            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            // P1 (going first) starts Turn 1 MainPhase with 4 cards (3 + 1) and 1/1 Mana.
            Assert.AreEqual(TurnPhase.Main, state.CurrentPhase);
            Assert.AreEqual(0, state.ActivePlayerIndex);
            Assert.AreEqual(4, state.Player0.Hand.Count);
            Assert.AreEqual(1, state.Player0.CurrentMana);
            Assert.AreEqual(1, state.Player0.MaxMana);
            Assert.AreEqual(2, state.Player0.CurrentEP);
            Assert.AreEqual(5, state.Player0.EvoUnlockTurn);

            // P2 (going second) starts Turn 1 MainPhase with 5 cards (3 + 2), 3 EP, and Turn 4 Evo unlock!
            _machine.ExecuteAction(state, PlayerAction.EndTurn(0));
            Assert.AreEqual(1, state.ActivePlayerIndex);
            Assert.AreEqual(5, state.Player1.Hand.Count);
            Assert.AreEqual(3, state.Player1.CurrentEP);
            Assert.AreEqual(4, state.Player1.EvoUnlockTurn);
        }

        [Test]
        public void EvolutionUnlockTurnsAndRush_P2UnlocksTurn4_P1UnlocksTurn5_RushCannotAttackLeaderSameTurn()
        {
            List<string> deckP0 = TestDatabaseHelper.BuildFixedDeck("NEU_001", 40); // 2/1 vanilla
            List<string> deckP1 = TestDatabaseHelper.BuildFixedDeck("NEU_001", 40);

            GameState state = _machine.CreateMatch(_db, Faction.Solara, deckP0, Faction.Umbral, deckP1, 2222UL, out _, forcedFirstPlayerIndex: 0, shuffleDecks: false);
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            // P0 plays a unit on Turn 4 and tries to evolve -> locked until Turn 5.
            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 0, 4);
            CardInstance p0Unit = state.Player0.Hand[0];
            _machine.ExecuteAction(state, PlayerAction.PlayCard(0, p0Unit.InstanceId));
            Assert.AreEqual(ActionValidationErrorCode.EvolutionLocked,
                _machine.ValidateAction(state, PlayerAction.EvolveUnit(0, p0Unit.InstanceId)).ErrorCode);

            // P1 Turn 4: Evolution IS unlocked for going-second player!
            _machine.ExecuteAction(state, PlayerAction.EndTurn(0));
            CardInstance p1Unit = state.Player1.Hand[0];
            _machine.ExecuteAction(state, PlayerAction.PlayCard(1, p1Unit.InstanceId));

            // Before Evolve: summoning sick, cannot attack unit or leader.
            Assert.AreEqual(ActionValidationErrorCode.CannotAttackSummoningSick,
                _machine.ValidateAction(state, PlayerAction.DeclareAttack(1, p1Unit.InstanceId, p0Unit.InstanceId)).ErrorCode);

            // Manual Evolve spends 1 EP (3 -> 2), grants Rush + +2/+2 (2/1 -> 4/3).
            _machine.ExecuteAction(state, PlayerAction.EvolveUnit(1, p1Unit.InstanceId));
            Assert.AreEqual(2, state.Player1.CurrentEP);
            Assert.IsTrue(p1Unit.HasKeyword(CardKeyword.Rush));

            // Cannot attack enemy Leader on summon turn with Rush only!
            Assert.AreEqual(ActionValidationErrorCode.CannotAttackLeaderWithRushOnly,
                _machine.ValidateAction(state, PlayerAction.DeclareAttack(1, p1Unit.InstanceId, PlayerAction.NoTarget)).ErrorCode);

            // CAN attack enemy Unit via Evolution Rush!
            _machine.ExecuteAction(state, PlayerAction.DeclareAttack(1, p1Unit.InstanceId, p0Unit.InstanceId));
            Assert.AreEqual(CardZone.Graveyard, p0Unit.CurrentZone);
            Assert.AreEqual(1, p1Unit.CurrentHealth); // 3 - 2 = 1

            // 1-per-turn manual Evolve limit prevents evolving a second unit on the same turn.
            CardInstance p1Second = state.Player1.Hand[0];
            _machine.ExecuteAction(state, PlayerAction.PlayCard(1, p1Second.InstanceId));
            Assert.AreEqual(ActionValidationErrorCode.ManualEvolveAlreadyUsed,
                _machine.ValidateAction(state, PlayerAction.EvolveUnit(1, p1Second.InstanceId)).ErrorCode);
        }

        [Test]
        public void WardStealthAndBarrier_EnforceCombatAndTargetingRules()
        {
            // P0: SYL_001 (1/1 Haste), SYL_005 (2/2 Stealth), SOL_009 (AoE 3 damage)
            // P1: SOL_003 (0/3 Ward -> Evo 2/5 Ward|Barrier), SYL_005 (2/2 Stealth)
            List<string> p0Deck = TestDatabaseHelper.BuildOrderedDeck("SYL_001", "SYL_005", "SOL_009");
            List<string> p1Deck = TestDatabaseHelper.BuildOrderedDeck("SOL_003", "SYL_005", "NEU_001");

            GameState state = _machine.CreateMatch(_db, Faction.Sylvan, p0Deck, Faction.Solara, p1Deck, 3333UL, out _, forcedFirstPlayerIndex: 0, shuffleDecks: false);
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            // P1 Turn 4: Play SYL_005 (2/2 Stealth) first on empty board so OnPlay:BounceAlly() has no ally to bounce,
            // then play SOL_003 (Ward) + Evolve (gains Barrier -> 2/5 Ward|Barrier).
            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 1, 4);
            CardInstance p1Stealth = state.Player1.Hand.First(c => c.Definition.CardId == "SYL_005");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(1, p1Stealth.InstanceId));
            Assert.IsTrue(p1Stealth.HasKeyword(CardKeyword.Stealth));

            CardInstance p1WardBarrier = state.Player1.Hand.First(c => c.Definition.CardId == "SOL_003");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(1, p1WardBarrier.InstanceId));
            _machine.ExecuteAction(state, PlayerAction.EvolveUnit(1, p1WardBarrier.InstanceId));
            Assert.IsTrue(p1WardBarrier.HasKeyword(CardKeyword.Ward));
            Assert.IsTrue(p1WardBarrier.HasKeyword(CardKeyword.Barrier));

            // P0 Turn 5: Play SYL_001 (1/1 Haste) and SYL_005 (2/2 Stealth).
            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 0, 5);
            CardInstance p0Haste = state.Player0.Hand.First(c => c.Definition.CardId == "SYL_001");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(0, p0Haste.InstanceId));

            // 1. Ward blocks Leader attack and non-Ward attack.
            Assert.AreEqual(ActionValidationErrorCode.MustAttackWard,
                _machine.ValidateAction(state, PlayerAction.DeclareAttack(0, p0Haste.InstanceId, PlayerAction.NoTarget)).ErrorCode);
            // 2. Stealth cannot be targeted.
            Assert.AreEqual(ActionValidationErrorCode.TargetHasStealth,
                _machine.ValidateAction(state, PlayerAction.DeclareAttack(0, p0Haste.InstanceId, p1Stealth.InstanceId)).ErrorCode);

            // 3. Attacking Ward+Barrier unit breaks Barrier (0 damage taken by defender; attacker still takes 2 and dies!).
            List<GameEvent> combatEvents = _machine.ExecuteAction(state, PlayerAction.DeclareAttack(0, p0Haste.InstanceId, p1WardBarrier.InstanceId));
            Assert.IsTrue(combatEvents.OfType<BarrierBrokenEvent>().Any(e => e.UnitInstanceId == p1WardBarrier.InstanceId));
            Assert.IsFalse(p1WardBarrier.HasKeyword(CardKeyword.Barrier));
            Assert.AreEqual(5, p1WardBarrier.CurrentHealth); // Barrier negated 1 damage!
            Assert.AreEqual(CardZone.Graveyard, p0Haste.CurrentZone);

            // 4. Stealth is hit by AoE (SOL_009 deals 3 to all enemy units, killing 2/2 Stealth and damaging 5 HP Ward -> 2 HP).
            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 0, 7);
            CardInstance aoe = state.Player0.Hand.First(c => c.Definition.CardId == "SOL_009");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(0, aoe.InstanceId));
            Assert.AreEqual(CardZone.Graveyard, p1Stealth.CurrentZone, "AoE damage must still hit Stealth units.");
            Assert.AreEqual(2, p1WardBarrier.CurrentHealth);
        }

        [Test]
        public void HandBurnOver9Cards_AndEmptyDeckLossReaperRule_FollowGddSections22And23()
        {
            // Small 12-card decks to trigger Hand Burn (> 9) and then Empty Deck Loss cleanly.
            List<string> smallDeckP0 = TestDatabaseHelper.BuildFixedDeck("NEU_001", 12);
            List<string> smallDeckP1 = TestDatabaseHelper.BuildFixedDeck("NEU_001", 20);

            GameState state = _machine.CreateMatch(_db, Faction.Solara, smallDeckP0, Faction.Umbral, smallDeckP1, 4444UL, out _, forcedFirstPlayerIndex: 0, shuffleDecks: false);
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            // P0 passes every turn without playing cards:
            // Starts Turn 1 with 4 cards (8 left in deck).
            // Turns 2..6 draw up to 9 cards (3 left in deck).
            // Turn 7 draws 10th card -> BURNED to Graveyard (Hand stays 9, SoulCount++).
            int burnCount = 0;
            bool sawEmptyDeckLoss = false;

            for (int step = 0; step < 30 && state.MatchResult == MatchResult.Ongoing; step++)
            {
                List<GameEvent> evts = _machine.ExecuteAction(state, PlayerAction.EndTurn(state.ActivePlayerIndex));
                burnCount += evts.OfType<CardBurnedEvent>().Count(e => e.PlayerId == 0);
                if (evts.OfType<EmptyDeckLossEvent>().Any(e => e.LosingPlayerId == 0))
                {
                    sawEmptyDeckLoss = true;
                }
            }

            Assert.IsTrue(burnCount >= 1, "Drawing while at 9/9 Hand must burn overflow cards to Graveyard.");
            Assert.AreEqual(9, state.Player0.Hand.Count);
            Assert.AreEqual(burnCount, state.Player0.Graveyard.Count);
            Assert.AreEqual(burnCount, state.Player0.SoulCount, "Burned cards must increment SoulCount.");
            Assert.IsTrue(sawEmptyDeckLoss, "Drawing from 0-card Deck must trigger EmptyDeckLossEvent.");
            Assert.AreEqual(MatchResult.Player2Win, state.MatchResult);
            Assert.AreEqual(TurnPhase.MatchOver, state.CurrentPhase);
        }
    }
}
