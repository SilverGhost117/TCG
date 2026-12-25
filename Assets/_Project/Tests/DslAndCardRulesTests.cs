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
    public sealed class DslAndCardRulesTests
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
        public void EffectScriptParser_ParsesAll77CardsInMasterCsvWithoutErrors()
        {
            Assert.AreEqual(77, _db.Count);
            var seenCommands = new HashSet<EffectCommandType>();

            for (int i = 0; i < _db.AllCards.Count; i++)
            {
                CardData card = _db.AllCards[i];
                EffectClause[] baseClauses = EffectScriptParser.ParseClauses(card.BaseEffectScripts);
                EffectClause[] evoClauses = EffectScriptParser.ParseClauses(card.EvoEffectScripts);

                CollectCommands(baseClauses, seenCommands);
                CollectCommands(evoClauses, seenCommands);
            }

            // All 24 DSL commands must appear and parse cleanly across the 77-card master catalog.
            Assert.AreEqual(24, seenCommands.Count);
        }

        /// <summary>
        /// SPEC FIX 1 VERIFICATION — AST_005 (Clockwork Foundry, Countdown 3):
        /// Countdown N = remaining ticks until expiration. TurnStartPhase decrements CurrentHealth by 1
        /// BEFORE scanning OnTurnStart. When CurrentHealth reaches 0, the Relic is destroyed and queues
        /// OnDeath WITHOUT firing OnTurnStart.
        /// Exact fire count for AST_005 (Countdown 3):
        ///   - Tick 1 (Turn 5 start): 3 -> 2 -> survives -> OnTurnStart fires #1 (summons 1st AST_T01).
        ///   - Tick 2 (Turn 6 start): 2 -> 1 -> survives -> OnTurnStart fires #2 (summons 2nd AST_T01).
        ///   - Tick 3 (Turn 7 start): 1 -> 0 -> expires  -> OnDeath fires #1 (draws 1), NO 3rd OnTurnStart.
        /// Total: OnTurnStart = 2 fires, OnDeath = 1 fire.
        /// </summary>
        [Test]
        public void SpecFix1_Ast005Countdown3_FiresOnTurnStartExactlyTwiceAndOnDeathOnceWithoutThirdSummon()
        {
            // Opening hand (indices 0..2): AST_005, NEU_001, NEU_001
            List<string> p0Deck = TestDatabaseHelper.BuildOrderedDeck("AST_005", "NEU_001", "NEU_001");
            List<string> p1Deck = TestDatabaseHelper.BuildFixedDeck("NEU_001", 40);

            GameState state = _machine.CreateMatch(_db, Faction.Astral, p0Deck, Faction.Solara, p1Deck, 101UL, out _, forcedFirstPlayerIndex: 0, shuffleDecks: false);
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            // Advance to P0 Turn 4 (4 Mana) and play AST_005 (Clockwork Foundry, Countdown 3).
            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 0, 4);
            CardInstance foundry = state.Player0.Hand.First(c => c.Definition.CardId == "AST_005");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(0, foundry.InstanceId));

            Assert.AreEqual(CardZone.Board, foundry.CurrentZone);
            Assert.AreEqual(3, foundry.CurrentHealth);
            Assert.AreEqual(0, CountBoardCardId(state.Player0, "AST_T01"));

            // Tick 1: P0 Turn 5 Start -> Countdown 3 -> 2 -> survives -> OnTurnStart fires #1 (1st Brass Automaton).
            List<GameEvent> tick1Events = AdvanceToNextTurnOfPlayer(state, 0);
            Assert.AreEqual(CardZone.Board, foundry.CurrentZone);
            Assert.AreEqual(2, foundry.CurrentHealth);
            Assert.AreEqual(1, CountBoardCardId(state.Player0, "AST_T01"));
            Assert.IsTrue(tick1Events.OfType<RelicCountdownTickedEvent>().Any(e => e.RelicInstanceId == foundry.InstanceId && e.RemainingCountdown == 2));

            // Tick 2: P0 Turn 6 Start -> Countdown 2 -> 1 -> survives -> OnTurnStart fires #2 (2nd Brass Automaton).
            List<GameEvent> tick2Events = AdvanceToNextTurnOfPlayer(state, 0);
            Assert.AreEqual(CardZone.Board, foundry.CurrentZone);
            Assert.AreEqual(1, foundry.CurrentHealth);
            Assert.AreEqual(2, CountBoardCardId(state.Player0, "AST_T01"));
            Assert.IsTrue(tick2Events.OfType<RelicCountdownTickedEvent>().Any(e => e.RelicInstanceId == foundry.InstanceId && e.RemainingCountdown == 1));

            // Tick 3: P0 Turn 7 Start -> Countdown 1 -> 0 -> destroyed BEFORE OnTurnStart -> OnDeath Draw(1) fires, NO 3rd summon!
            int handBeforeTick3 = state.Player0.Hand.Count;
            List<GameEvent> tick3Events = AdvanceToNextTurnOfPlayer(state, 0);
            Assert.AreEqual(CardZone.Graveyard, foundry.CurrentZone);
            Assert.AreEqual(2, CountBoardCardId(state.Player0, "AST_T01"), "AST_005 must fire OnTurnStart exactly 2 times (not 3).");
            Assert.IsTrue(tick3Events.OfType<CardDestroyedEvent>().Any(e => e.CardInstanceId == foundry.InstanceId && e.Reason == "CountdownExpired"));
            // Hand gained 1 from OnDeath:Draw(1) + 1 from normal Turn 7 DrawPhase = +2 cards (unless hand capped at 9).
            int expectedDrawEvents = tick3Events.OfType<CardDrawnEvent>().Count(e => e.PlayerId == 0)
                + tick3Events.OfType<CardBurnedEvent>().Count(e => e.PlayerId == 0);
            Assert.AreEqual(2, expectedDrawEvents, "Tick 3 should draw 1 from AST_005 OnDeath plus 1 from Turn 7 DrawPhase.");
            Assert.IsTrue(state.Player0.Hand.Count >= handBeforeTick3);
        }

        [Test]
        public void SpecFix2_Syl006FallbackTargetAndEvolvedBane_EmitsResolvedTargetIdsAndDestroysViaEffectDamage()
        {
            // P0 has NEU_001 (1 cost) + SYL_006 (4 cost: OnPlay:DamageUnit(2)|OnPlay:IfFlourish(1):DamageUnit(1); Evo: Bane, OnEvolve:DamageUnit(2))
            // P1 has SOL_004 (2/2) in Slot 0 and SOL_010 (7/7 Ward) in Slot 1.
            List<string> p0Deck = TestDatabaseHelper.BuildOrderedDeck("NEU_001", "SYL_006", "NEU_001");
            List<string> p1Deck = TestDatabaseHelper.BuildOrderedDeck("SOL_004", "SOL_010", "NEU_001");

            GameState state = _machine.CreateMatch(_db, Faction.Sylvan, p0Deck, Faction.Solara, p1Deck, 202UL, out _, forcedFirstPlayerIndex: 0, shuffleDecks: false);
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            // P1 plays SOL_004 (2/2) on Turn 2, SOL_010 (7/7 Ward) on Turn 8.
            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 1, 2);
            CardInstance enemyWeak = state.Player1.Hand.First(c => c.Definition.CardId == "SOL_004");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(1, enemyWeak.InstanceId));

            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 1, 8);
            CardInstance enemyBig = state.Player1.Hand.First(c => c.Definition.CardId == "SOL_010");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(1, enemyBig.InstanceId));

            // P0 Turn 9: Play NEU_001 first so Flourish 1 is active, then play SYL_006 targeting enemyWeak (2/2) for both clauses.
            // Clause 1 deals 2 damage -> kills enemyWeak (0 HP).
            // Clause 2 (IfFlourish(1):DamageUnit(1)) MUST fall back deterministically to enemyBig in Slot 1 and emit ResolvedTargetInstanceId!
            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 0, 9);
            CardInstance cheapCard = state.Player0.Hand.First(c => c.Definition.CardId == "NEU_001");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(0, cheapCard.InstanceId));

            CardInstance syl006 = state.Player0.Hand.First(c => c.Definition.CardId == "SYL_006");
            List<GameEvent> playEvents = _machine.ExecuteAction(
                state,
                PlayerAction.PlayCard(0, syl006.InstanceId, primaryTargetInstanceId: enemyWeak.InstanceId));

            List<EffectCommandResolvedEvent> dmgResolutions = playEvents
                .OfType<EffectCommandResolvedEvent>()
                .Where(e => e.CommandName == "DamageUnit")
                .ToList();

            Assert.AreEqual(2, dmgResolutions.Count);
            Assert.AreEqual(enemyWeak.InstanceId, dmgResolutions[0].ResolvedTargetInstanceId);
            Assert.IsFalse(dmgResolutions[0].UsedFallbackTarget);

            Assert.AreEqual(enemyWeak.InstanceId, dmgResolutions[1].RequestedTargetInstanceId);
            Assert.AreEqual(enemyBig.InstanceId, dmgResolutions[1].ResolvedTargetInstanceId);
            Assert.IsTrue(dmgResolutions[1].UsedFallbackTarget);
            Assert.AreEqual(CardZone.Graveyard, enemyWeak.CurrentZone);
            Assert.AreEqual(6, enemyBig.CurrentHealth); // 7 -> 6 from Flourish fallback ping!

            // Now Evolve SYL_006: gains Bane + Rush, fires OnEvolve:DamageUnit(2) on enemyBig (6 HP) -> Bane destroys enemyBig!
            List<GameEvent> evoEvents = _machine.ExecuteAction(
                state,
                PlayerAction.EvolveUnit(0, syl006.InstanceId, primaryTargetInstanceId: enemyBig.InstanceId));

            Assert.IsTrue(syl006.HasKeyword(CardKeyword.Bane));
            Assert.IsTrue(syl006.HasKeyword(CardKeyword.Rush));
            Assert.AreEqual(CardZone.Graveyard, enemyBig.CurrentZone, "Evolved SYL_006 Bane effect damage must destroy enemyBig.");
            Assert.IsTrue(evoEvents.OfType<CardDestroyedEvent>().Any(e => e.CardInstanceId == enemyBig.InstanceId));
        }

        [Test]
        public void Umb006_OnPlaySelfDamageAndDraw_AndEvolvedDrainHealsOnEffectAndCombatDamage()
        {
            List<string> p0Deck = TestDatabaseHelper.BuildOrderedDeck("UMB_006", "NEU_001", "NEU_001");
            List<string> p1Deck = TestDatabaseHelper.BuildOrderedDeck("NEU_003", "NEU_003", "NEU_001"); // 1/4 Ward

            GameState state = _machine.CreateMatch(_db, Faction.Umbral, p0Deck, Faction.Solara, p1Deck, 303UL, out _, forcedFirstPlayerIndex: 0, shuffleDecks: false);
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            // P1 plays two 1/4 Ironwatch Guards on Turn 2 & 3.
            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 1, 2);
            CardInstance guard1 = state.Player1.Hand.First(c => c.Definition.CardId == "NEU_003");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(1, guard1.InstanceId));

            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 1, 3);
            CardInstance guard2 = state.Player1.Hand.First(c => c.Definition.CardId == "NEU_003");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(1, guard2.InstanceId));

            // P0 Turn 5 (Evolution unlocked): Damage P0 Leader down first via UMB_006 OnPlay (20 -> 19) + Draw(1).
            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 0, 5);
            CardInstance duchess = state.Player0.Hand.First(c => c.Definition.CardId == "UMB_006");
            int handBefore = state.Player0.Hand.Count;
            _machine.ExecuteAction(state, PlayerAction.PlayCard(0, duchess.InstanceId));

            Assert.AreEqual(19, state.Player0.LeaderHealth);
            Assert.AreEqual(handBefore, state.Player0.Hand.Count); // -1 played + 1 drawn

            // Evolve UMB_006 -> gains Drain + Rush, OnEvolve:DamageUnit(3) on guard1 -> deals 3 damage, Drain heals Leader 19 -> 20 (clamped at Max 20)!
            _machine.ExecuteAction(state, PlayerAction.EvolveUnit(0, duchess.InstanceId, primaryTargetInstanceId: guard1.InstanceId));
            Assert.IsTrue(duchess.HasKeyword(CardKeyword.Drain));
            Assert.AreEqual(1, guard1.CurrentHealth); // 4 - 3
            Assert.AreEqual(20, state.Player0.LeaderHealth);

            // Attack guard2 (1/4) with evolved UMB_006 (5/4 Rush, Drain) on the same turn -> guard2 dies, duchess takes 1 -> 5/3!
            _machine.ExecuteAction(state, PlayerAction.DeclareAttack(0, duchess.InstanceId, guard2.InstanceId));
            Assert.AreEqual(CardZone.Graveyard, guard2.CurrentZone);
            Assert.AreEqual(3, duchess.CurrentHealth);
        }

        [Test]
        public void Neu007_AscensionRite_FreeAutoEvolvesBeforeUnlockTurnWithoutSpendingEpOrManualAllowance()
        {
            List<string> p0Deck = TestDatabaseHelper.BuildOrderedDeck("SOL_001", "NEU_007", "SOL_004");
            List<string> p1Deck = TestDatabaseHelper.BuildFixedDeck("NEU_001", 40);

            GameState state = _machine.CreateMatch(_db, Faction.Solara, p0Deck, Faction.Umbral, p1Deck, 404UL, out _, forcedFirstPlayerIndex: 0, shuffleDecks: false);
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            // P0 Turn 3: Play SOL_001 (2/3 Ward, summons 1/1 SOL_T01).
            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 0, 3);
            CardInstance captain = state.Player0.Hand.First(c => c.Definition.CardId == "SOL_001");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(0, captain.InstanceId));
            CardInstance squire = state.Player0.Board[1];

            // P0 Turn 4 (BEFORE P1's Turn 5 Evolution unlock!): Manual evolve must fail, but NEU_007 succeeds for FREE!
            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 0, 4);
            Assert.AreEqual(ActionValidationErrorCode.EvolutionLocked,
                _machine.ValidateAction(state, PlayerAction.EvolveUnit(0, captain.InstanceId)).ErrorCode);

            CardInstance rite = state.Player0.Hand.First(c => c.Definition.CardId == "NEU_007");
            List<GameEvent> events = _machine.ExecuteAction(state, PlayerAction.PlayCard(0, rite.InstanceId, primaryTargetInstanceId: captain.InstanceId));

            Assert.IsTrue(captain.IsEvolved);
            Assert.AreEqual(4, captain.CurrentAttack);
            Assert.AreEqual(5, captain.CurrentHealth);
            Assert.AreEqual(2, state.Player0.CurrentEP, "NEU_007 must not spend EP.");
            Assert.IsFalse(state.Player0.HasManuallyEvolvedThisTurn, "NEU_007 must not consume manual Evolution allowance.");
            // SOL_001's OnEvolve:BuffAllAllies(1,1) must have fired and buffed Sun Squire 1/1 -> 2/2!
            Assert.AreEqual(2, squire.CurrentAttack);
            Assert.AreEqual(2, squire.CurrentHealth);
            Assert.IsTrue(events.OfType<UnitEvolvedEvent>().Any(e => e.UnitInstanceId == captain.InstanceId && !e.IsManual));
        }

        [Test]
        public void SpecFix3_EvolutionScriptIsolation_EvolvedUmb001FiresOnDeathExactlyOnceNotMergedWithBase()
        {
            // UMB_001 Base: OnDeath:AddSoul(1)
            // UMB_001 Evo:  OnEvolve:AddSoul(2)|OnDeath:AddSoul(1)
            // If Base and Evo were wrongly merged, OnDeath would add +2 instead of +1 (plus +1 for entering Graveyard).
            List<string> p0Deck = TestDatabaseHelper.BuildOrderedDeck("UMB_001", "NEU_001", "NEU_001");
            List<string> p1Deck = TestDatabaseHelper.BuildOrderedDeck("PYR_004", "NEU_001", "NEU_001"); // Discard(1);DamageUnit(4)

            GameState state = _machine.CreateMatch(_db, Faction.Umbral, p0Deck, Faction.Pyroclast, p1Deck, 505UL, out _, forcedFirstPlayerIndex: 0, shuffleDecks: false);
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 0, 5);
            CardInstance bonePicker = state.Player0.Hand.First(c => c.Definition.CardId == "UMB_001");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(0, bonePicker.InstanceId));
            _machine.ExecuteAction(state, PlayerAction.EvolveUnit(0, bonePicker.InstanceId));
            Assert.AreEqual(2, state.Player0.SoulCount); // OnEvolve:AddSoul(2)

            // P1 kills evolved UMB_001 (3/3) using PYR_004 (Discard(1);DamageUnit(4)).
            _machine.ExecuteAction(state, PlayerAction.EndTurn(0));
            CardInstance ritual = state.Player1.Hand.First(c => c.Definition.CardId == "PYR_004");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(1, ritual.InstanceId, primaryTargetInstanceId: bonePicker.InstanceId));

            // SoulCount on P0 should be: 2 (from OnEvolve) + 1 (Graveyard entry) + 1 (single OnDeath:AddSoul(1)) = 4!
            Assert.AreEqual(CardZone.Graveyard, bonePicker.CurrentZone);
            Assert.AreEqual(4, state.Player0.SoulCount, "Evolved UMB_001 must fire OnDeath:AddSoul(1) only once, never merged with Base.");
        }

        [Test]
        public void All24DslCommands_GatesAndConditions_ExecuteCorrectly()
        {
            // Covers remaining commands & gates not yet directly exercised above:
            // SpendSoul (pass & fail gate), Discard (pass & fail gate), DestroyUnit, DestroyRelic,
            // BounceAlly, BounceEnemy, BuffAlly, BuffSelf, DamageSelf, DamageLeader, HealUnit,
            // RampMana, GainMana, GainEP, AttuneCharge, IfRally, IfApex, AddSoul.
            List<string> p0Deck = TestDatabaseHelper.BuildOrderedDeck(
                "SOL_002", // IfRally(3):BuffSelf(1,1)
                "PYR_002", // DamageSelf(1);BuffSelf(1,0)
                "SYL_004", // RampMana(1) / Evo: GainMana(2)
                "SYL_005", // BounceAlly() / Evo: BounceEnemy()
                "AST_001", // Attune + AttuneCharge(1)
                "AST_004", // Attune Spell (3 cost)
                "NEU_004", // DestroyRelic();Draw(1)
                "NEU_005", // BuffAlly(1,0)
                "NEU_006", // HealLeader(3) / Evo: HealUnit(4)
                "UMB_005", // DamageUnit(3) | SpendSoul(2);DamageLeader(3)
                "UMB_007", // Evo: SpendSoul(4);DestroyUnit()
                "PYR_004", // Discard(1);DamageUnit(4)
                "PYR_009", // DamageAllEnemyUnits(4) | IfApex:DamageLeader(2)
                "SYL_010"  // Evo: GainEP(1);BuffAllAllies(1,1)
            );
            List<string> p1Deck = TestDatabaseHelper.BuildOrderedDeck("UMB_003", "NEU_003", "SOL_010");

            GameState state = _machine.CreateMatch(_db, Faction.Solara, p0Deck, Faction.Umbral, p1Deck, 606UL, out _, forcedFirstPlayerIndex: 0, shuffleDecks: false);
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            // Helper to put any card in P0's hand cleanly via direct Core deck->hand draw isn't needed;
            // we execute DSL triggers directly via TurnPhaseMachine.TriggerStack + PlayCard!
            // Advance to Turn 5 so Mana/EP are ready.
            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 1, 2);
            CardInstance p1Relic = state.Player1.Hand.First(c => c.Definition.CardId == "UMB_003");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(1, p1Relic.InstanceId));

            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 0, 5);

            // 1. DamageSelf + BuffSelf (PYR_002: 2/3 -> 3/2)
            CardInstance brute = state.Player0.Hand.First(c => c.Definition.CardId == "PYR_002");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(0, brute.InstanceId));
            Assert.AreEqual(3, brute.CurrentAttack);
            Assert.AreEqual(2, brute.CurrentHealth);

            // 2. RampMana + GainMana (SYL_004: MaxMana 5 -> 6; Evo GainMana(2))
            CardInstance tender = state.Player0.Hand.First(c => c.Definition.CardId == "SYL_004");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(0, tender.InstanceId));
            Assert.AreEqual(6, state.Player0.MaxMana);
            int manaBeforeEvo = state.Player0.CurrentMana;
            _machine.ExecuteAction(state, PlayerAction.EvolveUnit(0, tender.InstanceId));
            Assert.AreEqual(manaBeforeEvo + 2, state.Player0.CurrentMana);

            // 3. BounceAlly (SYL_005 bounces brute back to P0 hand, reset to Base 2/3)
            // First put SYL_005 into play on next turn.
            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 0, 6);
            CardInstance trickster = state.Player0.Hand.First(c => c.Definition.CardId == "SYL_005");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(0, trickster.InstanceId, primaryTargetInstanceId: brute.InstanceId));
            Assert.AreEqual(CardZone.Hand, brute.CurrentZone);
            Assert.AreEqual(2, brute.CurrentAttack);
            Assert.AreEqual(3, brute.CurrentHealth);

            // 4. IfRally(3) on SOL_002 (brute + tender + trickster + SOL_002 = 4 units summoned >= 3 -> 1/2 becomes 2/3!)
            CardInstance recruit = state.Player0.Hand.First(c => c.Definition.CardId == "SOL_002");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(0, recruit.InstanceId));
            Assert.AreEqual(2, recruit.CurrentAttack);
            Assert.AreEqual(3, recruit.CurrentHealth);

            // 5. AttuneCharge + Spell Attune pulse (AST_001 + AST_004)
            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 0, 7);
            CardInstance starPupil = state.Player0.Hand.First(c => c.Definition.CardId == "AST_001");
            CardInstance cantrip = state.Player0.Hand.First(c => c.Definition.CardId == "AST_004");
            int cantripCostBefore = cantrip.CurrentManaCost;
            _machine.ExecuteAction(state, PlayerAction.PlayCard(0, starPupil.InstanceId));
            Assert.AreEqual(cantripCostBefore - 1, cantrip.CurrentManaCost);

            // 6. DestroyRelic (NEU_004 destroys enemy Relic or fizzles if already expired; play fresh relic on P1 first)
            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 1, 7);
            CardInstance p1Guard = state.Player1.Hand.First(c => c.Definition.CardId == "NEU_003");
            _machine.ExecuteAction(state, PlayerAction.PlayCard(1, p1Guard.InstanceId));
            CardInstance freshRelic = new CardInstance(9001, 1, _db.GetCard("AST_005"), CardZone.Board);
            freshRelic.BoardSlotIndex = 2;
            state.Player1.BoardInternal[2] = freshRelic;

            TestDatabaseHelper.AdvanceToPlayerTurn(_machine, state, 0, 8);
            // Make sure NEU_004 is in hand or execute directly
            var neu004 = new CardInstance(9002, 0, _db.GetCard("NEU_004"), CardZone.Hand);
            state.Player0.HandInternal.Add(neu004);
            _machine.ExecuteAction(state, PlayerAction.PlayCard(0, neu004.InstanceId, primaryTargetInstanceId: freshRelic.InstanceId));
            Assert.AreEqual(CardZone.Graveyard, freshRelic.CurrentZone);

            // 7. BounceEnemy (SYL_005 Evo) — ensure P1 has hand space so unit returns to Hand (not burned at 9/9).
            while (state.Player1.HandInternal.Count >= PlayerState.MaxHandSize)
            {
                state.Player1.HandInternal.RemoveAt(state.Player1.HandInternal.Count - 1);
            }

            _machine.ExecuteAction(state, PlayerAction.EvolveUnit(0, trickster.InstanceId, primaryTargetInstanceId: p1Guard.InstanceId));
            Assert.AreEqual(CardZone.Hand, p1Guard.CurrentZone);

            // 8. BuffAlly (NEU_005) & HealUnit (NEU_006 Evo)
            var neu005 = new CardInstance(9003, 0, _db.GetCard("NEU_005"), CardZone.Hand);
            state.Player0.HandInternal.Add(neu005);
            int atkBefore = recruit.CurrentAttack;
            _machine.ExecuteAction(state, PlayerAction.PlayCard(0, neu005.InstanceId, primaryTargetInstanceId: recruit.InstanceId));
            Assert.AreEqual(atkBefore + 1, recruit.CurrentAttack);

            recruit.CurrentHealth = 1; // Damage recruit to test HealUnit(4)
            var healEvt = new List<GameEvent>();
            var medic = new CardInstance(9004, 0, _db.GetCard("NEU_006"), CardZone.Board);
            _machine.TriggerStack.EnqueueCardTriggers(state, medic, TriggerType.OnEvolve, true, primaryTargetInstanceId: recruit.InstanceId);
            _machine.TriggerStack.Drain(state, healEvt);
            Assert.AreEqual(recruit.MaxHealth, recruit.CurrentHealth);

            // 9. SpendSoul gate FAIL vs PASS (UMB_005 & UMB_007)
            state.Player0.SoulCount = 1;
            int enemyHpBefore = state.Player1.LeaderHealth;
            var soulRend = new CardInstance(9005, 0, _db.GetCard("UMB_005"), CardZone.Hand);
            var gateFailEvents = new List<GameEvent>();
            _machine.TriggerStack.EnqueueCardTriggers(state, soulRend, TriggerType.OnPlay, false);
            _machine.TriggerStack.Drain(state, gateFailEvents);
            Assert.AreEqual(1, state.Player0.SoulCount, "SpendSoul(2) must fail when SoulCount == 1.");
            Assert.AreEqual(enemyHpBefore, state.Player1.LeaderHealth);
            Assert.IsTrue(gateFailEvents.OfType<EffectCommandResolvedEvent>().Any(e => e.CommandName == "SpendSoul" && !e.GatePassed));

            state.Player0.SoulCount = 6;
            var gatePassEvents = new List<GameEvent>();
            _machine.TriggerStack.EnqueueCardTriggers(state, soulRend, TriggerType.OnPlay, false);
            _machine.TriggerStack.Drain(state, gatePassEvents);
            Assert.AreEqual(4, state.Player0.SoulCount);
            Assert.AreEqual(enemyHpBefore - 3, state.Player1.LeaderHealth);

            // DestroyUnit via UMB_007 (SpendSoul(3);DestroyUnit())
            var enemyTarget = new CardInstance(9006, 1, _db.GetCard("SOL_010"), CardZone.Board);
            enemyTarget.BoardSlotIndex = 0;
            state.Player1.BoardInternal[0] = enemyTarget;
            var harvester = new CardInstance(9007, 0, _db.GetCard("UMB_007"), CardZone.Board);
            _machine.TriggerStack.EnqueueCardTriggers(state, harvester, TriggerType.OnEvolve, true, primaryTargetInstanceId: enemyTarget.InstanceId);
            _machine.TriggerStack.Drain(state, new List<GameEvent>());
            Assert.AreEqual(1, state.Player0.SoulCount);
            Assert.AreEqual(CardZone.Graveyard, enemyTarget.CurrentZone);

            // 10. Discard gate FAIL (empty hand) vs PASS
            state.Player0.HandInternal.Clear();
            var enemyTarget2 = new CardInstance(9008, 1, _db.GetCard("SOL_010"), CardZone.Board);
            enemyTarget2.BoardSlotIndex = 0;
            state.Player1.BoardInternal[0] = enemyTarget2;
            var ritual = new CardInstance(9009, 0, _db.GetCard("PYR_004"), CardZone.Hand);
            var discardFailEvents = new List<GameEvent>();
            _machine.TriggerStack.EnqueueCardTriggers(state, ritual, TriggerType.OnPlay, false, primaryTargetInstanceId: enemyTarget2.InstanceId);
            _machine.TriggerStack.Drain(state, discardFailEvents);
            Assert.AreEqual(7, enemyTarget2.CurrentHealth, "PYR_004 must abort DamageUnit(5) when Discard(1) gate fails on empty hand.");
            Assert.IsTrue(discardFailEvents.OfType<EffectCommandResolvedEvent>().Any(e => e.CommandName == "Discard" && !e.GatePassed));

            var fodder = new CardInstance(9010, 0, _db.GetCard("NEU_001"), CardZone.Hand);
            state.Player0.HandInternal.Add(fodder);
            _machine.TriggerStack.EnqueueCardTriggers(state, ritual, TriggerType.OnPlay, false, primaryTargetInstanceId: enemyTarget2.InstanceId, discardCardInstanceId: fodder.InstanceId);
            _machine.TriggerStack.Drain(state, new List<GameEvent>());
            Assert.AreEqual(CardZone.Graveyard, fodder.CurrentZone);
            Assert.AreEqual(2, enemyTarget2.CurrentHealth); // 7 - 5

            // 11. IfApex (MaxMana >= 7) on PYR_009 + GainEP on SYL_010
            int enemyHpBeforeApex = state.Player1.LeaderHealth;
            var eruption = new CardInstance(9011, 0, _db.GetCard("PYR_009"), CardZone.Hand);
            _machine.TriggerStack.EnqueueCardTriggers(state, eruption, TriggerType.OnPlay, false);
            _machine.TriggerStack.Drain(state, new List<GameEvent>());
            Assert.AreEqual(enemyHpBeforeApex - 2, state.Player1.LeaderHealth); // MaxMana >= 7 -> Apex deals 2!

            state.Player0.CurrentEP = 0;
            var worldtree = new CardInstance(9012, 0, _db.GetCard("SYL_010"), CardZone.Board);
            _machine.TriggerStack.EnqueueCardTriggers(state, worldtree, TriggerType.OnEvolve, true);
            _machine.TriggerStack.Drain(state, new List<GameEvent>());
            Assert.AreEqual(1, state.Player0.CurrentEP);
        }

        [Test]
        public void EffectTriggerStack_EnforcesFifoEvolveOrderAnd64WaveRecursionCap()
        {
            // Build synthetic cards for FIFO order (OnEvolve -> OnAllyEvolve -> OnEnemyEvolve) and infinite loop cap.
            var evolver = new CardData(
                "NEU_901", "Evolver", Faction.Neutral, SubFaction.Universal, CardType.Unit, Rarity.Common, false, 1,
                new CardStateData(1, 1, Array.Empty<KeywordEntry>(), Array.Empty<string>(), string.Empty),
                new CardStateData(3, 3, Array.Empty<KeywordEntry>(), new[] { "OnEvolve:AddSoul(1)" }, string.Empty),
                "tag", "Art/Cards/NEU_901");

            var allyListener = new CardData(
                "NEU_902", "Ally Listener", Faction.Neutral, SubFaction.Universal, CardType.Unit, Rarity.Common, false, 1,
                new CardStateData(1, 1, Array.Empty<KeywordEntry>(), new[] { "OnAllyEvolve:HealLeader(1)" }, string.Empty),
                new CardStateData(3, 3, Array.Empty<KeywordEntry>(), Array.Empty<string>(), string.Empty),
                "tag", "Art/Cards/NEU_902");

            var enemyListener = new CardData(
                "NEU_903", "Enemy Listener", Faction.Neutral, SubFaction.Universal, CardType.Unit, Rarity.Common, false, 1,
                new CardStateData(1, 1, Array.Empty<KeywordEntry>(), new[] { "OnEnemyEvolve:DamageLeader(1)" }, string.Empty),
                new CardStateData(3, 3, Array.Empty<KeywordEntry>(), Array.Empty<string>(), string.Empty),
                "tag", "Art/Cards/NEU_903");

            var loopUnit = new CardData(
                "NEU_904", "Infinite Loop", Faction.Neutral, SubFaction.Universal, CardType.Unit, Rarity.Common, false, 1,
                new CardStateData(1, 1, Array.Empty<KeywordEntry>(), new[] { "OnSummon:DamageSelf(1)", "OnDeath:Summon(NEU_904,1)" }, string.Empty),
                new CardStateData(3, 3, Array.Empty<KeywordEntry>(), Array.Empty<string>(), string.Empty),
                "tag", "Art/Cards/NEU_904");

            var customDb = new CardDatabase(new[] { evolver, allyListener, enemyListener, loopUnit });
            var deck = TestDatabaseHelper.BuildFixedDeck("NEU_901", 40);

            GameState state = _machine.CreateMatch(customDb, Faction.Solara, deck, Faction.Umbral, deck, 777UL, out _, forcedFirstPlayerIndex: 0, shuffleDecks: false);
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            // Place evolver (P0 Slot 0), allyListener (P0 Slot 1), enemyListener (P1 Slot 0).
            var evoInst = new CardInstance(500, 0, evolver, CardZone.Board) { BoardSlotIndex = 0 };
            var allyInst = new CardInstance(501, 0, allyListener, CardZone.Board) { BoardSlotIndex = 1 };
            var enemyInst = new CardInstance(502, 1, enemyListener, CardZone.Board) { BoardSlotIndex = 0 };
            state.Player0.BoardInternal[0] = evoInst;
            state.Player0.BoardInternal[1] = allyInst;
            state.Player1.BoardInternal[0] = enemyInst;

            evoInst.ApplyEvolution();
            var fifoEvents = new List<GameEvent>();
            _machine.TriggerStack.EnqueueEvolutionWave(state, evoInst);
            _machine.TriggerStack.Drain(state, fifoEvents);

            List<string> resolvedOrder = fifoEvents
                .OfType<EffectCommandResolvedEvent>()
                .Select(e => e.CommandName)
                .ToList();

            Assert.AreEqual(3, resolvedOrder.Count);
            Assert.AreEqual("AddSoul", resolvedOrder[0]);      // 1. OnEvolve
            Assert.AreEqual("HealLeader", resolvedOrder[1]);   // 2. OnAllyEvolve
            Assert.AreEqual("DamageLeader", resolvedOrder[2]); // 3. OnEnemyEvolve

            // Verify 64-wave recursion safeguard halts cleanly without StackOverflowException.
            var loopInst = new CardInstance(600, 0, loopUnit, CardZone.Board) { BoardSlotIndex = 2 };
            state.Player0.BoardInternal[2] = loopInst;
            var loopEvents = new List<GameEvent>();
            _machine.TriggerStack.EnqueueCardTriggers(state, loopInst, TriggerType.OnSummon, false);
            _machine.TriggerStack.Drain(state, loopEvents);

            Assert.IsTrue(loopEvents.OfType<TriggerDepthCapReachedEvent>().Any(e => e.MaxDepth == EffectTriggerStack.MaxResolutionWaves));
        }

        private List<GameEvent> AdvanceToNextTurnOfPlayer(GameState state, int playerId)
        {
            var allEvents = new List<GameEvent>();
            allEvents.AddRange(_machine.ExecuteAction(state, PlayerAction.EndTurn(state.ActivePlayerIndex)));
            if (state.MatchResult == MatchResult.Ongoing && state.ActivePlayerIndex != playerId)
            {
                allEvents.AddRange(_machine.ExecuteAction(state, PlayerAction.EndTurn(state.ActivePlayerIndex)));
            }

            return allEvents;
        }

        private static int CountBoardCardId(PlayerState player, string cardId)
        {
            int count = 0;
            for (int i = 0; i < PlayerState.BoardCapacity; i++)
            {
                if (player.Board[i] != null && player.Board[i].Definition.CardId == cardId)
                {
                    count++;
                }
            }

            return count;
        }

        [Test]
        public void OptionalSpendSoul_AcceptDeclineAndUnaffordable_PreservesGatingAndEmitsTypedPayloads()
        {
            GameState state = _machine.CreateMatch(
                _db,
                Faction.Umbral,
                TestDatabaseHelper.BuildFixedDeck("UMB_005", 40),
                Faction.Solara,
                TestDatabaseHelper.BuildFixedDeck("SOL_001", 40),
                5150UL,
                out _,
                forcedFirstPlayerIndex: 0,
                shuffleDecks: false);
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            _machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            state.Player0.MaxMana = 10;
            state.Player0.CurrentMana = 10;
            state.Player0.TurnNumber = 5;
            state.Player0.CurrentEP = 2;

            // Place an enemy target unit (7/7 SOL_010) on P1 board.
            CardInstance enemyUnit = state.CreateCardInstance(1, _db.GetCard("SOL_010"), CardZone.Board);
            enemyUnit.BoardSlotIndex = 0;
            state.Player1.BoardInternal[0] = enemyUnit;

            // 1. DECLINE Soulcraft on UMB_005 (OnPlay:DamageUnit(4)|OnPlay:SpendSoul(2);DamageLeader(3))
            //    Must deal 4 to enemy unit (7 -> 3), BANK Souls (5 + 1 Spell = 6), and skip DamageLeader(3)!
            state.Player0.SoulCount = 5;
            CardInstance soulRend1 = state.Player0.Hand[0];
            List<GameEvent> declineEvents = _machine.ExecuteAction(
                state,
                PlayerAction.PlayCard(0, soulRend1.InstanceId, primaryTargetInstanceId: enemyUnit.InstanceId, spendSoulChoice: false));

            Assert.AreEqual(3, enemyUnit.CurrentHealth, "Independent DamageUnit(4) clause must still execute when Soulcraft is declined.");
            Assert.AreEqual(20, state.Player1.LeaderHealth, "Chained DamageLeader(3) must abort when SpendSoul(2) is declined.");
            Assert.AreEqual(6, state.Player0.SoulCount, "Souls must be banked (5 intact + 1 from resolved Spell entering Graveyard).");
            EffectCommandResolvedEvent declineEvt = declineEvents.OfType<EffectCommandResolvedEvent>().First(e => e.CommandName == "SpendSoul");
            Assert.IsFalse(declineEvt.GatePassed);
            Assert.AreEqual(SpendSoulOutcome.Declined, declineEvt.SpendSoulOutcome);
            Assert.AreEqual(2, declineEvt.SoulCost);

            // 2. ACCEPT Soulcraft (default spendSoulChoice = true) on second UMB_005
            //    Must spend 2 Souls (6 - 2 + 1 = 5), kill enemy unit (3 - 4 <= 0), AND deal 3 to enemy Leader!
            CardInstance soulRend2 = state.Player0.Hand[0];
            List<GameEvent> acceptEvents = _machine.ExecuteAction(
                state,
                PlayerAction.PlayCard(0, soulRend2.InstanceId, primaryTargetInstanceId: enemyUnit.InstanceId));

            Assert.AreEqual(CardZone.Graveyard, enemyUnit.CurrentZone);
            Assert.AreEqual(17, state.Player1.LeaderHealth, "Accepted SpendSoul(2) must execute chained DamageLeader(3).");
            Assert.AreEqual(5, state.Player0.SoulCount, "6 - 2 spent + 1 resolved Spell = 5 Souls.");
            EffectCommandResolvedEvent acceptEvt = acceptEvents.OfType<EffectCommandResolvedEvent>().First(e => e.CommandName == "SpendSoul");
            Assert.IsTrue(acceptEvt.GatePassed);
            Assert.AreEqual(SpendSoulOutcome.Accepted, acceptEvt.SpendSoulOutcome);
            Assert.AreEqual(2, acceptEvt.SoulCost);

            // 3. UNAFFORDABLE Soulcraft (SoulCount = 1 < 2, spendSoulChoice = true) -> aborts cleanly with Unaffordable outcome.
            state.Player0.SoulCount = 1;
            CardInstance soulRend3 = state.Player0.Hand[0];
            List<GameEvent> unaffordableEvents = _machine.ExecuteAction(
                state,
                PlayerAction.PlayCard(0, soulRend3.InstanceId, primaryTargetInstanceId: PlayerAction.NoTarget, spendSoulChoice: true));

            Assert.AreEqual(17, state.Player1.LeaderHealth, "Unaffordable SpendSoul(2) must abort DamageLeader(3).");
            Assert.AreEqual(2, state.Player0.SoulCount, "1 intact + 1 resolved Spell = 2 Souls.");
            EffectCommandResolvedEvent unaffordableEvt = unaffordableEvents.OfType<EffectCommandResolvedEvent>().First(e => e.CommandName == "SpendSoul");
            Assert.IsFalse(unaffordableEvt.GatePassed);
            Assert.AreEqual(SpendSoulOutcome.Unaffordable, unaffordableEvt.SpendSoulOutcome);
            Assert.AreEqual(2, unaffordableEvt.SoulCost);

            // 4. Optional SpendSoul on Manual Evolve: UMB_007 (OnEvolve:SpendSoul(3);DestroyUnit())
            CardInstance enemyUnit2 = state.CreateCardInstance(1, _db.GetCard("SOL_010"), CardZone.Board);
            enemyUnit2.BoardSlotIndex = 0;
            state.Player1.BoardInternal[0] = enemyUnit2;

            CardInstance harvester = state.CreateCardInstance(0, _db.GetCard("UMB_007"), CardZone.Board);
            harvester.BoardSlotIndex = 0;
            state.Player0.BoardInternal[0] = harvester;
            state.Player0.SoulCount = 3;

            // Decline on Evolve -> unit still evolves to 6/7 Bane+Rush, but banks all 3 Souls and leaves enemyUnit2 alive!
            GameState acceptBranch = state.DeepClone();
            List<GameEvent> evoDeclineEvents = _machine.ExecuteAction(
                state,
                PlayerAction.EvolveUnit(0, harvester.InstanceId, primaryTargetInstanceId: enemyUnit2.InstanceId, spendSoulChoice: false));

            Assert.IsTrue(harvester.IsEvolved);
            Assert.AreEqual(3, state.Player0.SoulCount);
            Assert.AreEqual(CardZone.Board, enemyUnit2.CurrentZone);
            Assert.IsTrue(evoDeclineEvents.OfType<EffectCommandResolvedEvent>().Any(e => e.CommandName == "SpendSoul" && e.SpendSoulOutcome == SpendSoulOutcome.Declined));

            // Accept on cloned branch -> spends 3 Souls and destroys enemyUnit2!
            List<GameEvent> evoAcceptEvents = _machine.ExecuteAction(
                acceptBranch,
                PlayerAction.EvolveUnit(0, harvester.InstanceId, primaryTargetInstanceId: enemyUnit2.InstanceId, spendSoulChoice: true));

            Assert.AreEqual(0, acceptBranch.Player0.SoulCount);
            Assert.IsNull(acceptBranch.Player1.Board[0]);
            Assert.IsTrue(evoAcceptEvents.OfType<EffectCommandResolvedEvent>().Any(e => e.CommandName == "SpendSoul" && e.SpendSoulOutcome == SpendSoulOutcome.Accepted));
        }

        [Test]
        public void OptionalSpendSoul_MidStackDeepCloneAndEnvelopeHash_PreserveExactDecisionParity()
        {
            GameState stateDecline = _machine.CreateMatch(
                _db,
                Faction.Umbral,
                TestDatabaseHelper.BuildFixedDeck("UMB_005", 40),
                Faction.Solara,
                TestDatabaseHelper.BuildFixedDeck("SOL_001", 40),
                8080UL,
                out _,
                forcedFirstPlayerIndex: 0,
                shuffleDecks: false);
            _machine.ExecuteAction(stateDecline, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            _machine.ExecuteAction(stateDecline, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            stateDecline.Player0.SoulCount = 6;
            GameState stateAccept = stateDecline.DeepClone();

            CardInstance spellDecline = stateDecline.Player0.Hand[0];
            CardInstance spellAccept = stateAccept.Player0.Hand[0];

            // Enqueue OnPlay triggers mid-stack BEFORE draining (one with false, one with true).
            _machine.TriggerStack.EnqueueCardTriggers(stateDecline, spellDecline, TriggerType.OnPlay, false, spendSoulChoice: false);
            _machine.TriggerStack.EnqueueCardTriggers(stateAccept, spellAccept, TriggerType.OnPlay, false, spendSoulChoice: true);

            // Mid-stack DeepClone must preserve QueuedTrigger.SpendSoulChoice and identical GameStateHash!
            GameState midStackClone = stateDecline.DeepClone();
            ulong declineMidHash = Aethercrown.Core.Net.GameStateHasher.ComputeHash(stateDecline);
            ulong cloneMidHash = Aethercrown.Core.Net.GameStateHasher.ComputeHash(midStackClone);
            ulong acceptMidHash = Aethercrown.Core.Net.GameStateHasher.ComputeHash(stateAccept);

            Assert.AreEqual(declineMidHash, cloneMidHash, "Mid-stack DeepClone must match pre-drain state hash.");
            Assert.IsTrue(declineMidHash != acceptMidHash, "Mid-stack hash must distinguish QueuedTrigger.SpendSoulChoice.");

            // Drain original and mid-stack clone -> 100% identical post-drain hash, SoulCount, LeaderHealth, and events!
            var evtsOriginal = new List<GameEvent>();
            var evtsClone = new List<GameEvent>();
            _machine.TriggerStack.Drain(stateDecline, evtsOriginal);
            _machine.TriggerStack.Drain(midStackClone, evtsClone);

            Assert.AreEqual(
                Aethercrown.Core.Net.GameStateHasher.ComputeHash(stateDecline),
                Aethercrown.Core.Net.GameStateHasher.ComputeHash(midStackClone));
            Assert.AreEqual(6, stateDecline.Player0.SoulCount);
            Assert.AreEqual(6, midStackClone.Player0.SoulCount);
            Assert.AreEqual(evtsOriginal.Count, evtsClone.Count);
            Assert.AreEqual(
                evtsOriginal.OfType<EffectCommandResolvedEvent>().First(e => e.CommandName == "SpendSoul").SpendSoulOutcome,
                evtsClone.OfType<EffectCommandResolvedEvent>().First(e => e.CommandName == "SpendSoul").SpendSoulOutcome);

            // MatchCommandEnvelope.EnvelopeHash must distinguish accept vs. decline for the same PlayCard / EvolveUnit!
            var envAccept = new Aethercrown.Core.Net.MatchCommandEnvelope(
                "M_SOUL", 1, 0, PlayerAction.PlayCard(0, spellDecline.InstanceId, spendSoulChoice: true), declineMidHash);
            var envDecline = new Aethercrown.Core.Net.MatchCommandEnvelope(
                "M_SOUL", 1, 0, PlayerAction.PlayCard(0, spellDecline.InstanceId, spendSoulChoice: false), declineMidHash);

            Assert.IsTrue(envAccept.EnvelopeHash != envDecline.EnvelopeHash);
        }

        private static void CollectCommands(EffectClause[] clauses, HashSet<EffectCommandType> seen)
        {
            for (int i = 0; i < clauses.Length; i++)
            {
                for (int c = 0; c < clauses[i].Commands.Count; c++)
                {
                    seen.Add(clauses[i].Commands[c].CommandType);
                }
            }
        }
    }
}
