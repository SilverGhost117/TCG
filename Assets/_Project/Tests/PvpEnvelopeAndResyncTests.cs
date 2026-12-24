using System;
using System.Collections.Generic;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Net;
using Aethercrown.Core.Rules;
using Aethercrown.Core.Simulation;
using NUnit.Framework;

namespace Aethercrown.Tests
{
    [TestFixture]
    public sealed class PvpEnvelopeAndResyncTests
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
        public void AuthoritativeMatchHost_RejectsIllegalActionsAndEnvelopeTamperingWithoutMutatingState()
        {
            List<string> deck0 = TestDatabaseHelper.BuildOrderedDeck("SOL_001", "SOL_002", "SOL_003");
            List<string> deck1 = TestDatabaseHelper.BuildOrderedDeck("UMB_001", "UMB_002", "UMB_004");

            GameState initial = _machine.CreateMatch(_db, Faction.Solara, deck0, Faction.Umbral, deck1, 5150UL, out _, forcedFirstPlayerIndex: 0, shuffleDecks: false);
            var host = new AuthoritativeMatchHost("MATCH_001", initial, _machine);

            // Resolve mulligans legally (Seq 1 & Seq 2)
            MatchCommandResult m0 = host.SubmitCommand(new MatchCommandEnvelope("MATCH_001", 1, 0, PlayerAction.SubmitMulligan(0, Array.Empty<int>()), host.CurrentStateHash));
            Assert.IsTrue(m0.IsAccepted);
            MatchCommandResult m1 = host.SubmitCommand(new MatchCommandEnvelope("MATCH_001", 2, 1, PlayerAction.SubmitMulligan(1, Array.Empty<int>()), host.CurrentStateHash));
            Assert.IsTrue(m1.IsAccepted);

            ulong hashBeforeRejections = host.CurrentStateHash;
            int seqBeforeRejections = host.CurrentSeq;

            // 1. Wrong MatchId
            MatchCommandResult badMatch = host.SubmitCommand(new MatchCommandEnvelope("WRONG_MATCH", 3, 0, PlayerAction.EndTurn(0), hashBeforeRejections));
            Assert.IsFalse(badMatch.IsAccepted);
            Assert.AreEqual(MatchCommandRejectionReason.MatchIdMismatch, badMatch.RejectionReason);
            Assert.AreEqual(0, badMatch.AppliedEvents.Count);

            // 2. Out-of-order / duplicate sequence number
            MatchCommandResult dupSeq = host.SubmitCommand(new MatchCommandEnvelope("MATCH_001", 2, 0, PlayerAction.EndTurn(0), hashBeforeRejections));
            Assert.IsFalse(dupSeq.IsAccepted);
            Assert.AreEqual(MatchCommandRejectionReason.InvalidSequenceNumber, dupSeq.RejectionReason);
            Assert.IsTrue(dupSeq.RequiresResync);

            // 3. PlayerSlot spoofing (slot 1 submitting action claiming PlayerId 0)
            MatchCommandResult spoofSlot = host.SubmitCommand(new MatchCommandEnvelope("MATCH_001", 3, 1, PlayerAction.EndTurn(0), hashBeforeRejections));
            Assert.IsFalse(spoofSlot.IsAccepted);
            Assert.AreEqual(MatchCommandRejectionReason.PlayerSlotMismatch, spoofSlot.RejectionReason);

            // 4. Stale/corrupted ExpectedStateHash
            MatchCommandResult staleHash = host.SubmitCommand(new MatchCommandEnvelope("MATCH_001", 3, 0, PlayerAction.EndTurn(0), hashBeforeRejections ^ 0xFFUL));
            Assert.IsFalse(staleHash.IsAccepted);
            Assert.AreEqual(MatchCommandRejectionReason.StateHashMismatch, staleHash.RejectionReason);
            Assert.IsTrue(staleHash.RequiresResync);
            Assert.AreEqual(hashBeforeRejections, staleHash.ResultingStateHash);

            // 5. Illegal gameplay action: P1 (inactive) attempting EndTurn on P0's turn
            MatchCommandResult outOfTurn = host.SubmitCommand(new MatchCommandEnvelope("MATCH_001", 3, 1, PlayerAction.EndTurn(1), hashBeforeRejections));
            Assert.IsFalse(outOfTurn.IsAccepted);
            Assert.AreEqual(MatchCommandRejectionReason.IllegalAction, outOfTurn.RejectionReason);
            Assert.AreEqual(ActionValidationErrorCode.NotActivePlayer, outOfTurn.ActionErrorCode);

            // 6. Illegal gameplay action: P0 trying to play 3-Mana SOL_001 on Turn 1 (1 Mana)
            GameState snap = host.GetStateSnapshotCopy();
            CardInstance expensiveCard = snap.Player0.Hand[0]; // SOL_001 (cost 3)
            MatchCommandResult noMana = host.SubmitCommand(new MatchCommandEnvelope("MATCH_001", 3, 0, PlayerAction.PlayCard(0, expensiveCard.InstanceId), hashBeforeRejections));
            Assert.IsFalse(noMana.IsAccepted);
            Assert.AreEqual(MatchCommandRejectionReason.IllegalAction, noMana.RejectionReason);
            Assert.AreEqual(ActionValidationErrorCode.InsufficientMana, noMana.ActionErrorCode);

            // Authoritative state & Seq must be 100% untouched after all 6 rejections.
            Assert.AreEqual(seqBeforeRejections, host.CurrentSeq);
            Assert.AreEqual(hashBeforeRejections, host.CurrentStateHash);
        }

        [Test]
        public void SnapshotPlusDeltaResync_RecoversDesyncedReplicaToExactAuthoritativeHashAndState()
        {
            List<string> deck0 = TestDatabaseHelper.Build40CardDeck(_db, Faction.Solara);
            List<string> deck1 = TestDatabaseHelper.Build40CardDeck(_db, Faction.Umbral);

            GameState initial = _machine.CreateMatch(_db, Faction.Solara, deck0, Faction.Umbral, deck1, 77777UL, out _, forcedFirstPlayerIndex: 0);
            var host = new AuthoritativeMatchHost("MATCH_RESYNC", initial, _machine, autoCheckpointInterval: 0);
            var replica = new MatchReplicaClient("MATCH_RESYNC", 1, initial, _machine);

            // Apply Seq 1 & 2 to both host and replica (mulligans)
            MatchCommandEnvelope e1 = new MatchCommandEnvelope("MATCH_RESYNC", 1, 0, PlayerAction.SubmitMulligan(0, Array.Empty<int>()), host.CurrentStateHash);
            MatchCommandResult r1 = host.SubmitCommand(e1);
            Assert.IsTrue(replica.ApplyAuthoritativeResult(e1, r1, out _, out bool d1) && !d1);

            MatchCommandEnvelope e2 = new MatchCommandEnvelope("MATCH_RESYNC", 2, 1, PlayerAction.SubmitMulligan(1, Array.Empty<int>()), host.CurrentStateHash);
            MatchCommandResult r2 = host.SubmitCommand(e2);
            Assert.IsTrue(replica.ApplyAuthoritativeResult(e2, r2, out _, out bool d2) && !d2);

            // Host captures a DeepClone checkpoint at Seq 2, then executes 4 more commands (Seq 3..6) that replica misses!
            host.CaptureSnapshotCheckpoint();
            Assert.AreEqual(2, host.CheckpointSeq);

            var expectedDeltaEvents = new List<GameEvent>();
            for (int step = 0; step < 4; step++)
            {
                int active = host.ActivePlayerIndex;
                GameState hostView = host.GetStateSnapshotCopy();
                PlayerState activePlayer = hostView.GetPlayer(active);

                PlayerAction action = PlayerAction.EndTurn(active);
                for (int h = 0; h < activePlayer.Hand.Count; h++)
                {
                    PlayerAction play = PlayerAction.PlayCard(active, activePlayer.Hand[h].InstanceId);
                    if (_machine.ValidateAction(hostView, play).IsValid)
                    {
                        action = play;
                        break;
                    }
                }

                var env = new MatchCommandEnvelope("MATCH_RESYNC", host.CurrentSeq + 1, active, action, host.CurrentStateHash);
                MatchCommandResult res = host.SubmitCommand(env);
                Assert.IsTrue(res.IsAccepted);
                expectedDeltaEvents.AddRange(res.AppliedEvents);
            }

            Assert.AreEqual(6, host.CurrentSeq);
            Assert.AreEqual(4, host.DeltaCountSinceCheckpoint);
            Assert.AreEqual(2, replica.LastAppliedSeq);
            Assert.IsTrue(replica.LocalStateHash != host.CurrentStateHash);

            // Replica tries to submit with its stale hash -> host rejects with StateHashMismatch + RequiresResync.
            MatchCommandEnvelope staleEnv = replica.CreateEnvelope(PlayerAction.EndTurn(1));
            MatchCommandResult reject = host.SubmitCommand(staleEnv);
            Assert.IsFalse(reject.IsAccepted);
            Assert.IsTrue(reject.RequiresResync);

            // Host builds snapshot + delta resync package and replica applies it.
            MatchResyncPackage package = host.BuildResyncPackage();
            Assert.AreEqual(2, package.BaseSnapshot.SnapshotSeq);
            Assert.AreEqual(4, package.DeltaLog.Count);

            replica.ApplyResyncPackage(package, out List<GameEvent> replayedEvents);

            Assert.IsFalse(replica.NeedsResync);
            Assert.AreEqual(host.CurrentSeq, replica.LastAppliedSeq);
            Assert.AreEqual(host.CurrentStateHash, replica.LocalStateHash);
            Assert.AreEqual(GameStateHasher.ComputeHash(replica.LocalState), host.CurrentStateHash);
            Assert.AreEqual(expectedDeltaEvents.Count, replayedEvents.Count);
            for (int i = 0; i < expectedDeltaEvents.Count; i++)
            {
                Assert.AreEqual(expectedDeltaEvents[i].EventType, replayedEvents[i].EventType);
            }
        }
    }
}
