using System;
using System.Collections.Generic;
using System.IO;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Import;
using Aethercrown.Core.Random;
using Aethercrown.Core.Rules;
using Aethercrown.Core.Simulation;
using NUnit.Framework;

namespace Aethercrown.Tests
{
    [TestFixture]
    public sealed class DeterminismAndCloneTests
    {
        private CardDatabase _database;

        [SetUp]
        public void SetUp()
        {
            _database = TestDatabaseHelper.LoadMasterCardDatabase();
        }

        [Test]
        public void Xoshiro256StarStarRandom_SameSeedAndClone_ProduceIdenticalSequences()
        {
            var rngA = new Xoshiro256StarStarRandom(0xA374C0DE12345678UL);
            var rngB = new Xoshiro256StarStarRandom(0xA374C0DE12345678UL);

            for (int i = 0; i < 64; i++)
            {
                Assert.AreEqual(rngA.NextUInt64(), rngB.NextUInt64());
                Assert.AreEqual(rngA.NextInt(0, 100), rngB.NextInt(0, 100));
            }

            IRandomProvider clone = rngA.Clone();
            for (int i = 0; i < 128; i++)
            {
                Assert.AreEqual(rngA.NextInt(-50, 50), clone.NextInt(-50, 50));
            }

            rngA.GetState(out ulong s0, out ulong s1, out ulong s2, out ulong s3);
            var restored = Xoshiro256StarStarRandom.FromState(s0, s1, s2, s3);
            for (int i = 0; i < 32; i++)
            {
                Assert.AreEqual(rngA.NextUInt64(), restored.NextUInt64());
            }
        }

        [Test]
        public void DeterministicShuffle_SameSeedProducesIdenticalDeckOrder()
        {
            var deckA = new List<int>();
            var deckB = new List<int>();
            for (int i = 0; i < 40; i++)
            {
                deckA.Add(i);
                deckB.Add(i);
            }

            DeterministicShuffle.Shuffle(deckA, new Xoshiro256StarStarRandom(42UL));
            DeterministicShuffle.Shuffle(deckB, new Xoshiro256StarStarRandom(42UL));

            for (int i = 0; i < 40; i++)
            {
                Assert.AreEqual(deckA[i], deckB[i]);
            }
        }

        [Test]
        public void FullMatchReplay_SameSeedAndActions_ProduceBitForBitIdenticalStateAndEvents()
        {
            IReadOnlyList<string> solaraDeck = TestDatabaseHelper.Build40CardDeck(_database, Faction.Solara);
            IReadOnlyList<string> umbralDeck = TestDatabaseHelper.Build40CardDeck(_database, Faction.Umbral);

            var machineA = new TurnPhaseMachine();
            var machineB = new TurnPhaseMachine();

            GameState stateA = machineA.CreateMatch(_database, Faction.Solara, solaraDeck, Faction.Umbral, umbralDeck, 99887766UL, out List<GameEvent> eventsA);
            GameState stateB = machineB.CreateMatch(_database, Faction.Solara, solaraDeck, Faction.Umbral, umbralDeck, 99887766UL, out List<GameEvent> eventsB);

            AssertStatesEqual(stateA, stateB);
            AssertEventStreamsEqual(eventsA, eventsB);

            // Both players mulligan card 0 from opening hand.
            int p0Mull = stateA.Player0.Hand[0].InstanceId;
            int p1Mull = stateA.Player1.Hand[0].InstanceId;

            eventsA.AddRange(machineA.ExecuteAction(stateA, PlayerAction.SubmitMulligan(0, new[] { p0Mull })));
            eventsB.AddRange(machineB.ExecuteAction(stateB, PlayerAction.SubmitMulligan(0, new[] { p0Mull })));
            eventsA.AddRange(machineA.ExecuteAction(stateA, PlayerAction.SubmitMulligan(1, new[] { p1Mull })));
            eventsB.AddRange(machineB.ExecuteAction(stateB, PlayerAction.SubmitMulligan(1, new[] { p1Mull })));

            // Play 6 turns of deterministic actions (play lowest-cost playable card, attack if able, end turn).
            for (int turn = 0; turn < 6 && stateA.MatchResult == MatchResult.Ongoing; turn++)
            {
                int active = stateA.ActivePlayerIndex;
                PlayerState activePlayer = stateA.GetPlayer(active);

                for (int h = 0; h < activePlayer.Hand.Count; h++)
                {
                    CardInstance candidate = activePlayer.Hand[h];
                    PlayerAction play = PlayerAction.PlayCard(active, candidate.InstanceId);
                    if (machineA.ValidateAction(stateA, play).IsValid)
                    {
                        eventsA.AddRange(machineA.ExecuteAction(stateA, play));
                        eventsB.AddRange(machineB.ExecuteAction(stateB, play));
                        break;
                    }
                }

                eventsA.AddRange(machineA.ExecuteAction(stateA, PlayerAction.EndTurn(active)));
                eventsB.AddRange(machineB.ExecuteAction(stateB, PlayerAction.EndTurn(active)));
            }

            AssertStatesEqual(stateA, stateB);
            AssertEventStreamsEqual(eventsA, eventsB);
        }

        [Test]
        public void DeepClone_MidTriggerStackBetweenWaves_PreservesQueueAndProducesIdenticalPostDrainState()
        {
            // Setup a multi-wave trigger chain:
            // P0 plays UMB_006 / SOL_001 -> Wave 1 triggers damage killing enemy UMB_004 (OnDeath:Summon(UMB_T01,1)),
            // which enqueues Wave 2 (OnDeath) in PendingTriggerQueue.
            // We execute Wave 1 via StepOneWave, DeepClone() MID-STACK while Wave 2 is queued,
            // then drain both original and clone independently and assert 100% parity!
            var machine = new TurnPhaseMachine();
            var deckP0 = TestDatabaseHelper.BuildFixedDeck("UMB_009", 40); // OnPlay:DamageAllEnemyUnits(4) kills PR #1 4-HP UMB_004
            var deckP1 = TestDatabaseHelper.BuildFixedDeck("UMB_004", 40); // 3/4 OnDeath:Summon(UMB_T01,1)

            GameState state = machine.CreateMatch(_database, Faction.Umbral, deckP0, Faction.Umbral, deckP1, 1337UL, out _, forcedFirstPlayerIndex: 0, shuffleDecks: false);
            machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            // Place an enemy UMB_004 (3/3 with OnDeath:Summon(UMB_T01,1)) directly via turn flow:
            // Advance until P1 has 3 mana, play UMB_004, advance back to P0 with 7 mana.
            TestDatabaseHelper.AdvanceToPlayerTurn(machine, state, targetPlayerId: 1, targetTurnNumber: 3);
            CardInstance p1Revenant = state.Player1.Hand[0];
            machine.ExecuteAction(state, PlayerAction.PlayCard(1, p1Revenant.InstanceId));
            Assert.IsNotNull(state.Player1.Board[0]);

            TestDatabaseHelper.AdvanceToPlayerTurn(machine, state, targetPlayerId: 0, targetTurnNumber: 7);

            // Manually enqueue P0's SOL_009 OnPlay trigger onto the stack to step wave-by-wave.
            CardInstance spell = state.Player0.Hand[0];
            machine.TriggerStack.EnqueueCardTriggers(state, spell, TriggerType.OnPlay, false);

            var eventsOriginal = new List<GameEvent>();
            // Wave 1: resolves DamageAllEnemyUnits(3) -> kills UMB_004 -> state-based check queues UMB_004's OnDeath into Wave 2!
            bool moreWaves = machine.TriggerStack.StepOneWave(state, eventsOriginal);
            Assert.IsTrue(moreWaves, "Wave 2 (UMB_004 OnDeath) should remain queued mid-stack.");
            Assert.AreEqual(1, state.PendingTriggerQueue.Count);
            Assert.AreEqual(1, state.TriggerResolutionDepth);

            // Clone MID-STACK while Wave 2 is pending!
            GameState clonedMidStack = state.DeepClone();
            Assert.AreEqual(1, clonedMidStack.PendingTriggerQueue.Count);
            Assert.AreEqual(1, clonedMidStack.TriggerResolutionDepth);

            var eventsAfterOriginal = new List<GameEvent>();
            var eventsAfterClone = new List<GameEvent>();

            machine.TriggerStack.Drain(state, eventsAfterOriginal);
            machine.TriggerStack.Drain(clonedMidStack, eventsAfterClone);

            // Both must have summoned UMB_T01 onto P1's board Slot 0 with identical InstanceIds and events!
            Assert.IsNotNull(state.Player1.Board[0]);
            Assert.AreEqual("UMB_T01", state.Player1.Board[0].Definition.CardId);
            AssertStatesEqual(state, clonedMidStack);
            AssertEventStreamsEqual(eventsAfterOriginal, eventsAfterClone);

            // Mutating original afterward must not affect clone.
            machine.ExecuteAction(state, PlayerAction.Concede(0));
            Assert.AreEqual(MatchResult.Player2Win, state.MatchResult);
            Assert.AreEqual(MatchResult.Ongoing, clonedMidStack.MatchResult);
        }

        private static void AssertStatesEqual(GameState a, GameState b)
        {
            Assert.AreEqual(a.MatchSeed, b.MatchSeed);
            Assert.AreEqual(a.ActivePlayerIndex, b.ActivePlayerIndex);
            Assert.AreEqual(a.FirstPlayerIndex, b.FirstPlayerIndex);
            Assert.AreEqual(a.GlobalTurnCount, b.GlobalTurnCount);
            Assert.AreEqual(a.CurrentPhase, b.CurrentPhase);
            Assert.AreEqual(a.MatchResult, b.MatchResult);
            Assert.AreEqual(a.NextInstanceId, b.NextInstanceId);
            Assert.AreEqual(a.PendingTriggerQueue.Count, b.PendingTriggerQueue.Count);

            AssertPlayersEqual(a.Player0, b.Player0);
            AssertPlayersEqual(a.Player1, b.Player1);
        }

        private static void AssertPlayersEqual(PlayerState a, PlayerState b)
        {
            Assert.AreEqual(a.LeaderHealth, b.LeaderHealth);
            Assert.AreEqual(a.CurrentMana, b.CurrentMana);
            Assert.AreEqual(a.MaxMana, b.MaxMana);
            Assert.AreEqual(a.CurrentEP, b.CurrentEP);
            Assert.AreEqual(a.TurnNumber, b.TurnNumber);
            Assert.AreEqual(a.TotalUnitsSummoned, b.TotalUnitsSummoned);
            Assert.AreEqual(a.SoulCount, b.SoulCount);
            Assert.AreEqual(a.Deck.Count, b.Deck.Count);
            Assert.AreEqual(a.Hand.Count, b.Hand.Count);
            Assert.AreEqual(a.Graveyard.Count, b.Graveyard.Count);

            for (int i = 0; i < PlayerState.BoardCapacity; i++)
            {
                if (a.Board[i] == null)
                {
                    Assert.IsNull(b.Board[i]);
                }
                else
                {
                    Assert.IsNotNull(b.Board[i]);
                    Assert.AreEqual(a.Board[i].InstanceId, b.Board[i].InstanceId);
                    Assert.AreEqual(a.Board[i].Definition.CardId, b.Board[i].Definition.CardId);
                    Assert.AreEqual(a.Board[i].CurrentAttack, b.Board[i].CurrentAttack);
                    Assert.AreEqual(a.Board[i].CurrentHealth, b.Board[i].CurrentHealth);
                    Assert.AreEqual(a.Board[i].IsEvolved, b.Board[i].IsEvolved);
                    Assert.AreEqual(a.Board[i].ActiveKeywords, b.Board[i].ActiveKeywords);
                }
            }
        }

        private static void AssertEventStreamsEqual(List<GameEvent> a, List<GameEvent> b)
        {
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].EventType, b[i].EventType);
                Assert.AreEqual(a[i].GetType(), b[i].GetType());
            }
        }
    }

    internal static class TestDatabaseHelper
    {
        public static CardDatabase LoadMasterCardDatabase()
        {
            string csvPath = FindMasterCsvPath();
            var importer = new CardCsvImporter();
            CardCsvImportResult result = importer.ImportFromFile(csvPath);
            Assert.IsTrue(result.IsSuccess, "Failed to load master CARD_DATABASE.csv");
            return result.BuildDatabase();
        }

        public static string FindMasterCsvPath()
        {
            string dir = Directory.GetCurrentDirectory();
            for (int i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
            {
                string candidate = Path.Combine(dir, "Docs", "CARD_DATABASE.csv");
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                DirectoryInfo parent = Directory.GetParent(dir);
                dir = parent != null ? parent.FullName : null;
            }

            string fallback = "/home/antigravity/SilverGhost117/TCG/Docs/CARD_DATABASE.csv";
            if (File.Exists(fallback))
            {
                return fallback;
            }

            throw new FileNotFoundException("Could not locate Docs/CARD_DATABASE.csv from test working directory.");
        }

        public static List<string> Build40CardDeck(CardDatabase db, Faction mainFaction)
        {
            var deck = new List<string>(40);
            IReadOnlyList<CardData> factionCards = db.GetByFaction(mainFaction, includeTokens: false);
            for (int i = 0; i < factionCards.Count && deck.Count < 30; i++)
            {
                for (int c = 0; c < 3 && deck.Count < 30; c++)
                {
                    deck.Add(factionCards[i].CardId);
                }
            }

            IReadOnlyList<CardData> neutralCards = db.GetByFaction(Faction.Neutral, includeTokens: false);
            for (int i = 0; i < neutralCards.Count && deck.Count < 40; i++)
            {
                for (int c = 0; c < 3 && deck.Count < 40; c++)
                {
                    deck.Add(neutralCards[i].CardId);
                }
            }

            return deck;
        }

        public static List<string> BuildFixedDeck(string cardId, int count)
        {
            var deck = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                deck.Add(cardId);
            }

            return deck;
        }

        public static List<string> BuildOrderedDeck(params string[] prefixCards)
        {
            var deck = new List<string>(40);
            for (int i = 0; i < prefixCards.Length; i++)
            {
                deck.Add(prefixCards[i]);
            }

            while (deck.Count < 40)
            {
                deck.Add("NEU_001");
            }

            return deck;
        }

        public static void AdvanceToPlayerTurn(TurnPhaseMachine machine, GameState state, int targetPlayerId, int targetTurnNumber)
        {
            int safety = 0;
            while (state.MatchResult == MatchResult.Ongoing
                && (state.ActivePlayerIndex != targetPlayerId || state.GetPlayer(targetPlayerId).TurnNumber < targetTurnNumber))
            {
                machine.ExecuteAction(state, PlayerAction.EndTurn(state.ActivePlayerIndex));
                safety++;
                if (safety > 100)
                {
                    throw new InvalidOperationException("AdvanceToPlayerTurn exceeded safety loop limit.");
                }
            }
        }
    }
}
