using System;
using System.Collections.Generic;
using System.IO;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Import;
using Aethercrown.Core.Net;
using Aethercrown.Core.Rules;
using Aethercrown.Core.Simulation;
using Aethercrown.Unity.Netcode;
using NUnit.Framework;

namespace Aethercrown.Tests.Netcode
{
    [TestFixture]
    public sealed class LoopbackPvpTransportTests
    {
        private CardDatabase _db;
        private TurnPhaseMachine _machine;

        [SetUp]
        public void SetUp()
        {
            _db = LoadMasterDatabase();
            _machine = new TurnPhaseMachine();
        }

        [Test]
        public void LoopbackPeers_MultiTurnPvpMatch_ReceiveIdenticalGameEventStreamsAndStateHashes()
        {
            var network = new LoopbackMatchNetwork();
            network.ConnectBoth("PVP_LOOP_001");

            List<string> deck0 = Build40CardDeck(_db, Faction.Solara);
            List<string> deck1 = Build40CardDeck(_db, Faction.Umbral);
            GameState initial = _machine.CreateMatch(_db, Faction.Solara, deck0, Faction.Umbral, deck1, 20261224UL, out _, forcedFirstPlayerIndex: 0);

            var hostAuthority = new AuthoritativeMatchHost("PVP_LOOP_001", initial, new TurnPhaseMachine());
            var hostReplica = new MatchReplicaClient("PVP_LOOP_001", 0, initial, new TurnPhaseMachine());
            var guestReplica = new MatchReplicaClient("PVP_LOOP_001", 1, initial, new TurnPhaseMachine());

            var hostEvents = new List<GameEvent>();
            var guestEvents = new List<GameEvent>();

            using (var hostSession = new PvpMatchSessionCoordinator(network.HostEndpoint, hostReplica, hostAuthority))
            using (var guestSession = new PvpMatchSessionCoordinator(network.GuestEndpoint, guestReplica))
            {
                hostSession.OnEventsCommitted += evts => hostEvents.AddRange(evts);
                guestSession.OnEventsCommitted += evts => guestEvents.AddRange(evts);

                // Opening Mulligans across loopback transport (Seq 1 then Seq 2)
                hostSession.SubmitLocalAction(PlayerAction.SubmitMulligan(0, new[] { hostReplica.LocalState.Player0.Hand[0].InstanceId }));
                network.PumpAll();
                guestSession.SubmitLocalAction(PlayerAction.SubmitMulligan(1, Array.Empty<int>()));
                network.PumpAll();

                Assert.AreEqual(TurnPhase.Main, hostReplica.LocalState.CurrentPhase);
                Assert.AreEqual(hostReplica.LocalStateHash, guestReplica.LocalStateHash);
                Assert.AreEqual(hostAuthority.CurrentStateHash, guestReplica.LocalStateHash);

                // Verify illegal-action rejection over loopback (inactive Guest tries EndTurn on P0's turn)
                int seqBeforeIllegal = hostAuthority.CurrentSeq;
                guestSession.SubmitLocalAction(PlayerAction.EndTurn(1));
                network.PumpAll();
                Assert.IsNotNull(guestSession.LastRejectedResult);
                Assert.AreEqual(MatchCommandRejectionReason.IllegalAction, guestSession.LastRejectedResult.RejectionReason);
                Assert.AreEqual(ActionValidationErrorCode.NotActivePlayer, guestSession.LastRejectedResult.ActionErrorCode);
                Assert.AreEqual(seqBeforeIllegal, hostAuthority.CurrentSeq);
                Assert.AreEqual(hostReplica.LocalStateHash, guestReplica.LocalStateHash);

                // Play 6 full turns across both loopback peers (play affordable cards + end turn)
                for (int turn = 0; turn < 6 && hostReplica.LocalState.MatchResult == MatchResult.Ongoing; turn++)
                {
                    int active = hostReplica.LocalState.ActivePlayerIndex;
                    PvpMatchSessionCoordinator activeSession = active == 0 ? hostSession : guestSession;
                    PlayerState activePlayer = activeSession.Replica.LocalState.GetPlayer(active);

                    for (int h = 0; h < activePlayer.Hand.Count; h++)
                    {
                        PlayerAction play = PlayerAction.PlayCard(active, activePlayer.Hand[h].InstanceId);
                        if (_machine.ValidateAction(activeSession.Replica.LocalState, play).IsValid)
                        {
                            activeSession.SubmitLocalAction(play);
                            network.PumpAll();
                            Assert.AreEqual(hostReplica.LocalStateHash, guestReplica.LocalStateHash);
                            break;
                        }
                    }

                    activeSession.SubmitLocalAction(PlayerAction.EndTurn(active));
                    network.PumpAll();
                    Assert.AreEqual(hostReplica.LocalStateHash, guestReplica.LocalStateHash);
                }

                // Verify IDENTICAL GameEvent streams across both loopback peers!
                Assert.IsTrue(hostEvents.Count > 15);
                Assert.AreEqual(hostEvents.Count, guestEvents.Count);
                for (int i = 0; i < hostEvents.Count; i++)
                {
                    Assert.AreEqual(hostEvents[i].EventType, guestEvents[i].EventType);
                    Assert.AreEqual(hostEvents[i].GetType(), guestEvents[i].GetType());
                }

                Assert.AreEqual(hostReplica.CommittedEventHistory.Count, guestReplica.CommittedEventHistory.Count);
                Assert.AreEqual(hostAuthority.CurrentSeq, hostReplica.LastAppliedSeq);
                Assert.AreEqual(hostAuthority.CurrentSeq, guestReplica.LastAppliedSeq);

                // Explicit forfeit -> terminal MatchResult on both peers
                guestSession.RequestForfeit();
                network.PumpAll();
                Assert.AreEqual(MatchResult.Player1Win, hostSession.MatchResult);
                Assert.AreEqual(MatchResult.Player1Win, guestSession.MatchResult);
                Assert.AreEqual(hostReplica.LocalStateHash, guestReplica.LocalStateHash);
            }
        }

        [Test]
        public void LoopbackPeers_DesyncedGuestAutomaticallyRecoversViaSnapshotAndDeltaResync()
        {
            var network = new LoopbackMatchNetwork();
            network.ConnectBoth("PVP_RESYNC_001");

            List<string> deck0 = Build40CardDeck(_db, Faction.Solara);
            List<string> deck1 = Build40CardDeck(_db, Faction.Sylvan);
            GameState initial = _machine.CreateMatch(_db, Faction.Solara, deck0, Faction.Sylvan, deck1, 424242UL, out _, forcedFirstPlayerIndex: 0);

            var hostAuthority = new AuthoritativeMatchHost("PVP_RESYNC_001", initial, new TurnPhaseMachine(), autoCheckpointInterval: 0);
            var hostReplica = new MatchReplicaClient("PVP_RESYNC_001", 0, initial, new TurnPhaseMachine());
            var guestReplica = new MatchReplicaClient("PVP_RESYNC_001", 1, initial, new TurnPhaseMachine());

            using (var hostSession = new PvpMatchSessionCoordinator(network.HostEndpoint, hostReplica, hostAuthority))
            using (var guestSession = new PvpMatchSessionCoordinator(network.GuestEndpoint, guestReplica))
            {
                hostSession.SubmitLocalAction(PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
                network.PumpAll();
                guestSession.SubmitLocalAction(PlayerAction.SubmitMulligan(1, Array.Empty<int>()));
                network.PumpAll();

                // Simulate packet loss to Guest while Host advances a turn
                hostAuthority.CaptureSnapshotCheckpoint();
                network.DropBroadcastsToSlot1 = true;

                hostSession.SubmitLocalAction(PlayerAction.EndTurn(0));
                network.PumpAll();

                Assert.AreEqual(3, hostAuthority.CurrentSeq);
                Assert.AreEqual(2, guestReplica.LastAppliedSeq);

                // Restore network; Guest sends stale EndTurn with outdated Seq/Hash -> rejected -> auto-resynced!
                network.DropBroadcastsToSlot1 = false;
                guestSession.SubmitLocalAction(PlayerAction.EndTurn(1));
                network.PumpAll();

                Assert.AreEqual(1, guestSession.ResyncAppliedCount);
                Assert.IsFalse(guestReplica.NeedsResync);
                Assert.AreEqual(hostAuthority.CurrentSeq, guestReplica.LastAppliedSeq);
                Assert.AreEqual(hostAuthority.CurrentStateHash, guestReplica.LocalStateHash);

                // Guest can now submit legal EndTurn cleanly in lockstep!
                guestSession.SubmitLocalAction(PlayerAction.EndTurn(1));
                network.PumpAll();
                Assert.AreEqual(hostAuthority.CurrentSeq, guestReplica.LastAppliedSeq);
                Assert.AreEqual(hostAuthority.CurrentStateHash, guestReplica.LocalStateHash);
            }
        }

        [Test]
        public void LoopbackTimers_TurnTimeout_DisconnectReconnectGrace_AndForfeitResolveToMatchResult()
        {
            var network = new LoopbackMatchNetwork();
            network.ConnectBoth("PVP_TIMERS_001");

            List<string> deck0 = Build40CardDeck(_db, Faction.Solara);
            List<string> deck1 = Build40CardDeck(_db, Faction.Umbral);
            GameState initial = _machine.CreateMatch(_db, Faction.Solara, deck0, Faction.Umbral, deck1, 8888UL, out _, forcedFirstPlayerIndex: 0);

            var timerConfig = new MatchTimerConfig(turnDurationMs: 10000, actionInactivityTimeoutMs: 5000, disconnectGraceDurationMs: 4000);
            var hostAuthority = new AuthoritativeMatchHost("PVP_TIMERS_001", initial, new TurnPhaseMachine());
            var hostReplica = new MatchReplicaClient("PVP_TIMERS_001", 0, initial, new TurnPhaseMachine());
            var guestReplica = new MatchReplicaClient("PVP_TIMERS_001", 1, initial, new TurnPhaseMachine());

            using (var hostSession = new PvpMatchSessionCoordinator(network.HostEndpoint, hostReplica, hostAuthority, timerConfig))
            using (var guestSession = new PvpMatchSessionCoordinator(network.GuestEndpoint, guestReplica, null, timerConfig))
            {
                hostSession.SubmitLocalAction(PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
                network.PumpAll();
                guestSession.SubmitLocalAction(PlayerAction.SubmitMulligan(1, Array.Empty<int>()));
                network.PumpAll();
                Assert.AreEqual(0, hostReplica.LocalState.ActivePlayerIndex);

                // 1. Action inactivity timer expires (5000ms) -> Host forces authoritative EndTurn -> Active flips to Player 1!
                hostSession.Tick(5000);
                network.PumpAll();
                Assert.AreEqual(1, hostReplica.LocalState.ActivePlayerIndex);
                Assert.AreEqual(1, guestReplica.LocalState.ActivePlayerIndex);
                Assert.AreEqual(hostReplica.LocalStateHash, guestReplica.LocalStateHash);

                // 2. Guest disconnects, waits 2000ms (< 4000ms grace), then reconnects -> NO forfeit + auto-resync!
                network.SimulateDisconnect(1);
                network.PumpAll();
                Assert.IsTrue(hostSession.Timers.IsPeerDisconnected(1));

                hostSession.Tick(2000);
                network.PumpAll();
                Assert.AreEqual(MatchResult.Ongoing, hostSession.MatchResult);

                network.SimulateReconnect(1);
                network.PumpAll();
                Assert.IsFalse(hostSession.Timers.IsPeerDisconnected(1));
                Assert.IsTrue(guestSession.ResyncAppliedCount >= 1);
                Assert.AreEqual(MatchResult.Ongoing, hostSession.MatchResult);

                // 3. Guest disconnects again and exceeds 4000ms grace window -> authoritative Forfeit -> Player1Win!
                network.SimulateDisconnect(1);
                network.PumpAll();
                hostSession.Tick(4000);
                network.PumpAll();

                Assert.AreEqual(MatchResult.Player1Win, hostAuthority.MatchResult);
                Assert.AreEqual(MatchResult.Player1Win, hostSession.MatchResult);
            }
        }

        [Test]
        public void WireSerializerAndNgoRelayAdapter_RoundTripEnvelopeAndReportMissingPackagesSafely()
        {
            var env = new MatchCommandEnvelope(
                "MATCH_WIRE_99",
                7,
                1,
                PlayerAction.PlayCard(1, 42, primaryTargetInstanceId: 11, secondaryTargetInstanceId: 12, discardCardInstanceId: 5),
                0xCAFEBABE12345678UL);

            byte[] bytes = MatchEnvelopeWireSerializer.SerializeEnvelope(env);
            MatchCommandEnvelope decoded = MatchEnvelopeWireSerializer.DeserializeEnvelope(bytes);

            Assert.AreEqual(env.MatchId, decoded.MatchId);
            Assert.AreEqual(env.Seq, decoded.Seq);
            Assert.AreEqual(env.PlayerSlot, decoded.PlayerSlot);
            Assert.AreEqual(env.ExpectedStateHash, decoded.ExpectedStateHash);
            Assert.AreEqual(env.PlayerAction.ActionType, decoded.PlayerAction.ActionType);
            Assert.AreEqual(42, decoded.PlayerAction.SourceInstanceId);
            Assert.AreEqual(11, decoded.PlayerAction.PrimaryTargetInstanceId);
            Assert.AreEqual(12, decoded.PlayerAction.SecondaryTargetInstanceId);
            Assert.AreEqual(5, decoded.PlayerAction.DiscardCardInstanceId);

            // NGO+Relay adapter compiles cleanly without NGO/Relay packages and surfaces diagnostic error via OnTransportError.
            var ngoTransport = new UnityNgoRelayMatchTransport();
            string error = string.Empty;
            ngoTransport.OnTransportError += msg => error = msg;
            ngoTransport.Connect("MATCH_NGO", 0);
            Assert.AreEqual("UnityNGO+Relay", ngoTransport.TransportName);
            Assert.IsFalse(string.IsNullOrEmpty(error));
        }

        private static CardDatabase LoadMasterDatabase()
        {
            string dir = Directory.GetCurrentDirectory();
            string csvPath = "/home/antigravity/SilverGhost117/TCG/Docs/CARD_DATABASE.csv";
            for (int i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
            {
                string candidate = Path.Combine(dir, "Docs", "CARD_DATABASE.csv");
                if (File.Exists(candidate))
                {
                    csvPath = candidate;
                    break;
                }

                DirectoryInfo parent = Directory.GetParent(dir);
                dir = parent != null ? parent.FullName : null;
            }

            CardCsvImportResult res = new CardCsvImporter().ImportFromFile(csvPath);
            Assert.IsTrue(res.IsSuccess);
            return res.BuildDatabase();
        }

        private static List<string> Build40CardDeck(CardDatabase db, Faction mainFaction)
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
    }
}
