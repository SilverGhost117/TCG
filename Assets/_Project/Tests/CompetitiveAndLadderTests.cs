using System;
using System.Collections.Generic;
using System.Linq;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Competitive;
using Aethercrown.Core.Deck;
using Aethercrown.Core.Rules;
using Aethercrown.Core.Simulation;
using NUnit.Framework;

namespace Aethercrown.Tests
{
    [TestFixture]
    public sealed class CompetitiveAndLadderTests
    {
        private CardDatabase _db;
        private RankedLadderService _ladder;

        [SetUp]
        public void SetUp()
        {
            _db = TestDatabaseHelper.LoadMasterCardDatabase();
            _ladder = new RankedLadderService();
        }

        [Test]
        public void PracticeVsAi_AgentPlaysLegalTurnsAndDoesNotModifyMmrOrLadder()
        {
            var machine = new TurnPhaseMachine();
            var ai = new PracticeAiAgent(machine);

            List<string> deck0 = TestDatabaseHelper.Build40CardDeck(_db, Faction.Solara);
            List<string> deck1 = TestDatabaseHelper.Build40CardDeck(_db, Faction.Pyroclast);
            GameState state = machine.CreateMatch(_db, Faction.Solara, deck0, Faction.Pyroclast, deck1, 9001UL, out _, forcedFirstPlayerIndex: 0);

            // Both seats driven by PracticeAiAgent must produce 100% legal actions until match concludes or turn cap.
            int actionsExecuted = 0;
            while (state.MatchResult == MatchResult.Ongoing && actionsExecuted < 250)
            {
                int seat = state.CurrentPhase == TurnPhase.Mulligan
                    ? (!state.Player0.HasSubmittedMulligan ? 0 : 1)
                    : state.ActivePlayerIndex;

                PlayerAction next = ai.DecideNextAction(state, seat);
                Assert.IsNotNull(next);
                Assert.IsTrue(machine.ValidateAction(state, next).IsValid, "PracticeAiAgent produced an illegal action.");
                machine.ExecuteAction(state, next);
                actionsExecuted++;
            }

            Assert.IsTrue(actionsExecuted > 10);

            RankedStanding standing = RankedStanding.CreateInitial("2026-S1");
            StandingUpdateResult practiceResult = _ladder.RecordMatchResult(standing, MatchQueueType.PracticeVsAi, PlayerMatchOutcome.Win, 1500);
            Assert.AreEqual(0, practiceResult.LpDelta);
            Assert.AreEqual(0, practiceResult.MmrDelta);
            Assert.AreEqual(standing.RankedMmr, practiceResult.NewStanding.RankedMmr);
            Assert.AreEqual(standing.CasualMmr, practiceResult.NewStanding.CasualMmr);
            Assert.AreEqual(standing.Tier, practiceResult.NewStanding.Tier);
        }

        [Test]
        public void UnrankedCasual_UpdatesCasualMmrOnlyWithoutAffectingRankedTierOrLp()
        {
            RankedStanding initial = RankedStanding.CreateInitial("2026-S1");
            StandingUpdateResult win = _ladder.RecordMatchResult(initial, MatchQueueType.UnrankedCasual, PlayerMatchOutcome.Win, 1200);

            Assert.IsTrue(win.MmrDelta > 0);
            Assert.AreEqual(0, win.LpDelta);
            Assert.AreEqual(initial.CasualMmr + win.MmrDelta, win.NewStanding.CasualMmr);
            Assert.AreEqual(initial.RankedMmr, win.NewStanding.RankedMmr);
            Assert.AreEqual(RankTier.Bronze, win.NewStanding.Tier);
            Assert.AreEqual(3, win.NewStanding.Division);
            Assert.AreEqual(0, win.NewStanding.LeaguePoints);

            StandingUpdateResult loss = _ladder.RecordMatchResult(win.NewStanding, MatchQueueType.UnrankedCasual, PlayerMatchOutcome.Loss, 1200);
            Assert.IsTrue(loss.MmrDelta < 0);
            Assert.AreEqual(win.NewStanding.CasualMmr + loss.MmrDelta, loss.NewStanding.CasualMmr);
        }

        [Test]
        public void RankedLadder_ClimbsBronzeToAetherMaster_TracksPeakTier_AppliesSoftResetAndRewards()
        {
            RankedStanding standing = RankedStanding.CreateInitial("2026-S1");

            // Loss at Bronze III 0 LP clamps cleanly at 0 LP (no underflow).
            StandingUpdateResult floorLoss = _ladder.RecordMatchResult(standing, MatchQueueType.RankedLadder, PlayerMatchOutcome.Loss, 1200);
            Assert.AreEqual(RankTier.Bronze, floorLoss.NewStanding.Tier);
            Assert.AreEqual(3, floorLoss.NewStanding.Division);
            Assert.AreEqual(0, floorLoss.NewStanding.LeaguePoints);
            Assert.AreEqual(0, floorLoss.LpDelta);

            // Climb all the way from Bronze III to Aether Master via consecutive wins.
            standing = floorLoss.NewStanding;
            int safety = 0;
            while (standing.Tier < RankTier.AetherMaster && safety < 100)
            {
                StandingUpdateResult res = _ladder.RecordMatchResult(standing, MatchQueueType.RankedLadder, PlayerMatchOutcome.Win, standing.RankedMmr);
                standing = res.NewStanding;
                safety++;
            }

            Assert.AreEqual(RankTier.AetherMaster, standing.Tier);
            Assert.AreEqual(0, standing.Division);
            Assert.AreEqual(RankTier.AetherMaster, standing.PeakTier);
            Assert.IsTrue(standing.RankedMmr > MmrCalculator.DefaultStartingMmr);

            // End-of-season transition with default soft-reset policy + seasonal rewards.
            CardSetAllowlist s1Allowlist = CardSetAllowlist.CreateUnlimited("2026-S1");
            CardSetAllowlist s2Allowlist = CardSetAllowlist.CreateUnlimited("2026-S2");
            var season1 = new SeasonDefinition("2026-S1", "Season 1: Ascension", s1Allowlist, null);
            var season2 = new SeasonDefinition("2026-S2", "Season 2: Eclipse", s2Allowlist, null);

            SeasonResetResult reset = _ladder.ApplySeasonSoftReset(standing, season1, season2);
            Assert.AreEqual("2026-S1", reset.PreviousSeasonId);
            Assert.AreEqual("2026-S2", reset.NewSeasonId);
            Assert.AreEqual(RankTier.AetherMaster, reset.AchievedPeakTier);
            Assert.AreEqual(6, reset.GrantedRewards.Count); // Bronze..AetherMaster cumulative rewards
            Assert.IsTrue(reset.GrantedRewards.Any(r => r.ExclusiveCosmeticId == "2026-S1_TITLE_AETHER_MASTER"));

            // Default soft reset moves Aether Master -> Diamond III 0 LP and pulls RankedMmr halfway toward 1200.
            Assert.AreEqual("2026-S2", reset.NewSeasonStanding.SeasonId);
            Assert.AreEqual(RankTier.Diamond, reset.NewSeasonStanding.Tier);
            Assert.AreEqual(3, reset.NewSeasonStanding.Division);
            Assert.AreEqual(0, reset.NewSeasonStanding.LeaguePoints);
            Assert.AreEqual((standing.RankedMmr + MmrCalculator.DefaultStartingMmr) / 2, reset.NewSeasonStanding.RankedMmr);
            Assert.AreEqual(0, reset.NewSeasonStanding.Wins);
            Assert.AreEqual(0, reset.NewSeasonStanding.WinStreak);
        }

        [Test]
        public void DeckValidator_SetRotationAllowlistAndBanlist_RejectsRotatedOrBannedCards()
        {
            List<string> legalSolaraDeck = TestDatabaseHelper.Build40CardDeck(_db, Faction.Solara);

            // Standard allowlist containing all cards currently in legalSolaraDeck -> passes!
            CardSetAllowlist fullStandard = CardSetAllowlist.CreateStrict("Standard", "2026-S1", legalSolaraDeck);
            DeckValidationResult validRes = DeckValidator.Validate(Faction.Solara, legalSolaraDeck, _db, fullStandard);
            Assert.IsTrue(validRes.IsValid);

            // Rotate out SOL_001 (omit from allowlist) -> fails with CardNotInAllowedSet!
            var rotatedIds = new HashSet<string>(legalSolaraDeck, StringComparer.Ordinal);
            rotatedIds.Remove("SOL_001");
            CardSetAllowlist rotatedStandard = CardSetAllowlist.CreateStrict("Standard", "2026-S2", rotatedIds);
            DeckValidationResult rotatedRes = DeckValidator.Validate(Faction.Solara, legalSolaraDeck, _db, rotatedStandard);
            Assert.IsFalse(rotatedRes.IsValid);
            Assert.IsTrue(rotatedRes.Errors.Any(e => e.Code == DeckValidationErrorCode.CardNotInAllowedSet && e.CardId == "SOL_001"));

            // Unlimited allowlist with explicit ban on NEU_001 -> fails with CardNotInAllowedSet for NEU_001!
            CardSetAllowlist bannedUnlimited = CardSetAllowlist.CreateUnlimited("2026-S2", new[] { "NEU_001" });
            DeckValidationResult bannedRes = DeckValidator.Validate(Faction.Solara, legalSolaraDeck, _db, bannedUnlimited);
            Assert.IsFalse(bannedRes.IsValid);
            Assert.IsTrue(bannedRes.Errors.Any(e => e.Code == DeckValidationErrorCode.CardNotInAllowedSet && e.CardId == "NEU_001"));
        }

        [Test]
        public void PracticeAiAgent_BuildStarterDeck_IsLegal40CardDeckForAll5Factions()
        {
            Faction[] factions = { Faction.Solara, Faction.Umbral, Faction.Sylvan, Faction.Pyroclast, Faction.Astral };
            for (int i = 0; i < factions.Length; i++)
            {
                Faction f = factions[i];
                IReadOnlyList<string> deck = PracticeAiAgent.BuildStarterDeck(_db, f);
                Assert.AreEqual(40, deck.Count, "Starter deck for " + f + " must contain exactly 40 cards.");
                DeckValidationResult res = DeckValidator.Validate(f, deck, _db);
                Assert.IsTrue(res.IsValid, "Starter deck for " + f + " failed DeckValidator: " + string.Join("; ", res.Errors));
            }
        }

        [Test]
        public void PracticeAiAgent_OnePlyHeuristic_TakesLethalLeaderAttackAndClearsWardFirst()
        {
            var machine = new TurnPhaseMachine();
            var ai = new PracticeAiAgent(machine);

            IReadOnlyList<string> deck0 = PracticeAiAgent.BuildStarterDeck(_db, Faction.Solara);
            IReadOnlyList<string> deck1 = PracticeAiAgent.BuildStarterDeck(_db, Faction.Umbral);
            GameState state = machine.CreateMatch(_db, Faction.Solara, deck0, Faction.Umbral, deck1, 424242UL, out _, forcedFirstPlayerIndex: 0);

            // Resolve opening mulligan cleanly.
            machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            // Place a ready 7/7 attacker (SOL_010) on P0 board and set Enemy Leader HP to 4 -> AI must take lethal!
            CardData bigUnit = _db.GetCard("SOL_010");
            CardInstance attacker = state.CreateCardInstance(0, bigUnit, CardZone.Board);
            attacker.BoardSlotIndex = 0;
            attacker.SummonedOnTurn = 0;
            attacker.AttacksUsedThisTurn = 0;
            state.Player0.BoardInternal[0] = attacker;
            state.Player1.LeaderHealth = 4;

            PlayerAction lethalAction = ai.DecideNextAction(state, 0);
            Assert.AreEqual(PlayerActionType.DeclareAttack, lethalAction.ActionType);
            Assert.AreEqual(attacker.InstanceId, lethalAction.SourceInstanceId);
            Assert.AreEqual(PlayerAction.NoTarget, lethalAction.PrimaryTargetInstanceId);

            // Now add an enemy Ward unit (with 0 mana left) -> 1-ply AI must clear the Ward blocker rather than pass!
            state.Player0.CurrentMana = 0;
            CardData wardUnit = _db.GetCard("SOL_003");
            CardInstance blocker = state.CreateCardInstance(1, wardUnit, CardZone.Board);
            blocker.BoardSlotIndex = 0;
            blocker.SummonedOnTurn = 0;
            state.Player1.BoardInternal[0] = blocker;

            PlayerAction wardTradeAction = ai.DecideNextAction(state, 0);
            Assert.AreEqual(PlayerActionType.DeclareAttack, wardTradeAction.ActionType);
            Assert.AreEqual(attacker.InstanceId, wardTradeAction.SourceInstanceId);
            Assert.AreEqual(blocker.InstanceId, wardTradeAction.PrimaryTargetInstanceId);
        }
    }
}

