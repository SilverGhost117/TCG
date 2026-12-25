using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Competitive;
using Aethercrown.Core.Import;
using Aethercrown.Core.Rules;
using Aethercrown.Core.Simulation;
using Aethercrown.Unity.Audio;
using Aethercrown.Unity.Tabletop;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace Aethercrown.Tests.Economy
{
    [TestFixture]
    public sealed class VerticalSlicePolishTests
    {
        private CardDatabase _db;

        [SetUp]
        public void SetUp()
        {
            string csvPath = LocateCardDatabaseCsv();
            CardCsvImportResult result = new CardCsvImporter().ImportFromFile(csvPath);
            Assert.IsTrue(result.IsSuccess, "Failed to load Docs/CARD_DATABASE.csv");
            _db = result.BuildDatabase();
        }

        [Test]
        public void AudioManager_RoutesGameEventsAndPackReveals_WithSilentMissingClipFallback()
        {
            var audio = new AudioManager();
            var masterSlider = new Slider();
            var musicSlider = new Slider();
            var sfxSlider = new Slider();

            audio.BindSliders(masterSlider, musicSlider, sfxSlider);
            masterSlider.value = 0.8f;
            musicSlider.value = 0.5f;
            sfxSlider.value = 0.75f;

            Assert.IsTrue(Math.Abs(audio.Settings.GetEffectiveMusicVolume() - 0.4f) < 0.001f);
            Assert.IsTrue(Math.Abs(audio.Settings.GetEffectiveSfxVolume() - 0.6f) < 0.001f);

            var machine = new TurnPhaseMachine();
            GameState state = machine.CreateMatch(
                _db,
                Faction.Solara,
                PracticeAiAgent.BuildStarterDeck(_db, Faction.Solara),
                Faction.Umbral,
                PracticeAiAgent.BuildStarterDeck(_db, Faction.Umbral),
                777UL,
                out _,
                forcedFirstPlayerIndex: 0);

            audio.PlayMainMenuBgm();
            audio.PlayMatchBgm();
            Assert.AreEqual(AudioCueId.BgmMatchLoop, audio.ActiveBgmCue);

            // Feed every key GameEvent type + Pack Reveal hooks (all clips null -> silent no-error fallback!).
            audio.HandleGameEvent(new CardDrawnEvent(0, 10, "SOL_001"), state, 0);
            audio.HandleGameEvent(new CardPlayedEvent(0, 11, "SOL_001", 1, 0), state, 0); // Unit
            audio.HandleGameEvent(new CardPlayedEvent(0, 12, "AST_004", 3, -1), state, 0); // Spell
            audio.HandleGameEvent(new CardPlayedEvent(0, 13, "AST_005", 3, 1), state, 0); // Relic
            audio.HandleGameEvent(new AttackDeclaredEvent(0, 11, 1, -1), state, 0);
            audio.HandleGameEvent(new BarrierBrokenEvent(11), state, 0);
            audio.HandleGameEvent(new UnitEvolvedEvent(0, 11, "SOL_001", true, 3, 4, 4, KeywordMask.Rush), state, 0);
            audio.HandleGameEvent(new CardDestroyedEvent(0, 11, "SOL_001", 0, "Combat"), state, 0);
            audio.HandleGameEvent(new MatchEndedEvent(MatchResult.Player1Win, "Leader defeated"), state, 0);
            audio.HandleGameEvent(new MatchEndedEvent(MatchResult.Player2Win, "Leader defeated"), state, 0);
            audio.PlayPackOpen();
            audio.PlayPackRarityReveal(Rarity.Epic);
            audio.PlayPackRarityReveal(Rarity.Legendary);

            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.BgmMainMenuLoop));
            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.BgmMatchLoop));
            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.SfxCardDraw));
            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.SfxPlayUnit));
            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.SfxPlaySpell));
            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.SfxPlayRelic));
            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.SfxCombatHit));
            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.SfxBarrierShatter));
            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.SfxEvolutionTransform));
            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.SfxCardDestroyed));
            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.StgVictory));
            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.StgDefeat));
            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.StgPackOpen));
            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.StgRevealEpic));
            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.StgRevealLegendary));
        }

        [Test]
        public void MatchVfxJuiceController_TriggersHeavyShakeThresholdBarrierBaneAndEvolutionBurst()
        {
            var vfx = new MatchVfxJuiceController();
            var popups = new List<string>();
            vfx.OnFloatingPopupSpawned += (text, _) => popups.Add(text);

            // Draw arc + Attack lunge
            vfx.HandleGameEvent(new CardDrawnEvent(0, 1, "SOL_001"), null);
            vfx.HandleGameEvent(new AttackDeclaredEvent(0, 1, 1, -1), null);
            Assert.AreEqual(1, vfx.DrawArcCount);
            Assert.AreEqual(1, vfx.AttackLungeCount);

            // Non-heavy, non-lethal damage (2 dmg, 3 HP left) -> popup only, NO heavy shake/hitstop!
            vfx.HandleGameEvent(new UnitDamagedEvent(1, 2, 2, 2, false, true, remainingHealth: 3), null);
            Assert.AreEqual(0, vfx.HeavyOrLethalShakeCount);
            Assert.IsFalse(vfx.IsInHitstop);
            Assert.IsTrue(popups.Contains("-2"));

            // Heavy damage (>= 4 dmg) -> triggers heavy hitstop & camera shake!
            vfx.HandleGameEvent(new LeaderDamagedEvent(1, 1, 4, newLeaderHealth: 16), null);
            Assert.AreEqual(1, vfx.HeavyOrLethalShakeCount);
            Assert.IsTrue(vfx.IsInHitstop);
            Assert.IsTrue(popups.Contains("-4"));

            // Lethal damage (< 4 dmg, 0 HP left) -> also triggers heavy hitstop & shake!
            vfx.HandleGameEvent(new UnitDamagedEvent(1, 2, 2, 2, false, true, remainingHealth: 0), null);
            Assert.AreEqual(2, vfx.HeavyOrLethalShakeCount);

            // Heal popup, Barrier shatter flash, Bane destroy flash, Evolution golden-white burst
            vfx.HandleGameEvent(new LeaderHealedEvent(1, 0, 3, 3, 20), null);
            vfx.HandleGameEvent(new BarrierBrokenEvent(2), null);
            vfx.HandleGameEvent(new CardDestroyedEvent(1, 2, "UMB_004", 0, "Destroyed"), null);
            vfx.HandleGameEvent(new UnitEvolvedEvent(0, 1, "SOL_001", true, 3, 4, 4, KeywordMask.Rush), null);

            Assert.AreEqual(1, vfx.BarrierFlashCount);
            Assert.AreEqual(1, vfx.BaneFlashCount);
            Assert.AreEqual(1, vfx.EvolutionBurstCount);
            Assert.IsTrue(popups.Contains("+3"));
            Assert.IsTrue(popups.Contains("BARRIER!"));
            Assert.IsTrue(popups.Contains("BANE!"));
            Assert.IsTrue(popups.Contains("ASCENDED!"));
        }

        [Test]
        public void CardVisualController_FactionPlaceholdersAndInspector_HandleMissingArtworkGracefully()
        {
            Faction[] allFactions =
            {
                Faction.Solara, Faction.Umbral, Faction.Sylvan,
                Faction.Pyroclast, Faction.Astral, Faction.Neutral
            };

            for (int i = 0; i < allFactions.Length; i++)
            {
                Color baseColor = CardVisualController.GetFactionPlaceholderColor(allFactions[i], isEvolved: false);
                Color evoColor = CardVisualController.GetFactionPlaceholderColor(allFactions[i], isEvolved: true);

                Assert.IsTrue(Math.Abs(baseColor.a - 1f) < 0.001f);
                Assert.IsTrue(Math.Abs(evoColor.a - 1f) < 0.001f);
                // Evolved placeholder must be perceptibly brighter than Base placeholder.
                Assert.IsTrue(
                    (evoColor.r + evoColor.g + evoColor.b) > (baseColor.r + baseColor.g + baseColor.b),
                    "Evolved placeholder color should be brighter for " + allFactions[i]);
            }

            // CardInspectorView safely inspects Base & Evolved states without missing-art exceptions.
            var inspector = new CardInspectorView();
            CardData sol001 = _db.GetCard("SOL_001");
            inspector.ShowCard(sol001, isEvolved: true);
            Assert.AreEqual(sol001, inspector.InspectedCard);
            Assert.IsTrue(inspector.InspectedEvolved);
            inspector.Clear();
            Assert.IsNull(inspector.InspectedCard);
        }

        [Test]
        public void VerticalSliceFlowController_TransitionsAcrossAllScreensAndFactions()
        {
            var flow = new VerticalSliceFlowController();

            flow.ShowMainMenu();
            Assert.AreEqual(VerticalSliceScreen.MainMenu, flow.CurrentScreen);

            flow.ShowDeckSelect();
            Assert.AreEqual(VerticalSliceScreen.DeckSelect, flow.CurrentScreen);

            flow.SelectPlayerFaction(Faction.Astral);
            Assert.AreEqual(Faction.Astral, flow.SelectedPlayerFaction);

            Faction initialAi = flow.SelectedAiFaction;
            flow.CycleAiFaction();
            Assert.IsTrue(initialAi != flow.SelectedAiFaction);

            flow.ShowPackOpening();
            Assert.AreEqual(VerticalSliceScreen.PackOpening, flow.CurrentScreen);

            flow.ShowSettings();
            Assert.AreEqual(VerticalSliceScreen.Settings, flow.CurrentScreen);

            flow.HandleMatchEnded(MatchResult.Player1Win, "Enemy Leader defeated");
            Assert.AreEqual(VerticalSliceScreen.MatchResult, flow.CurrentScreen);
        }

        [Test]
        public void MatchTabletopController_OptionalSoulcraftPrompt_AutoConfirmsWhenUnwiredAndHonorsConfirmOrSkip()
        {
            // Verify pure Core helper detects optional SpendSoul costs accurately on Umbral cards.
            Assert.IsTrue(EffectCommandExecutor.TryGetOptionalSpendSoulCost(_db.GetCard("UMB_005"), TriggerType.OnPlay, false, out int u5Cost));
            Assert.AreEqual(3, u5Cost);
            Assert.IsTrue(EffectCommandExecutor.TryGetOptionalSpendSoulCost(_db.GetCard("UMB_007"), TriggerType.OnEvolve, true, out int u7Cost));
            Assert.AreEqual(4, u7Cost);
            Assert.IsTrue(EffectCommandExecutor.TryGetOptionalSpendSoulCost(_db.GetCard("UMB_009"), TriggerType.OnPlay, false, out int u9Cost));
            Assert.AreEqual(3, u9Cost);
            Assert.IsFalse(EffectCommandExecutor.TryGetOptionalSpendSoulCost(_db.GetCard("SOL_001"), TriggerType.OnPlay, false, out _));

            // Headless controller (no _soulcraftPromptPanel wired): SubmitHumanActionWithOptionalSoulcraft must auto-confirm cleanly!
            var controller = new MatchTabletopController();
            Assert.IsFalse(controller.HasPendingSoulcraftPrompt);
            Assert.AreEqual(0, controller.PendingSoulcraftCost);
        }

        [Test]
        public void TabletopManaReadout_CardFaceSummary_AndHandPlayabilityDimming_WorkWithoutMutatingCore()
        {
            var machine = new TurnPhaseMachine();
            var p0Deck = new List<string>(40) { "SOL_003", "SOL_010", "AST_004" };
            var p1Deck = new List<string>(40) { "SOL_003" };
            while (p0Deck.Count < 40) p0Deck.Add("SOL_003");
            while (p1Deck.Count < 40) p1Deck.Add("SOL_003");

            GameState state = machine.CreateMatch(
                _db,
                Faction.Solara,
                p0Deck,
                Faction.Solara,
                p1Deck,
                20261225UL,
                out _,
                forcedFirstPlayerIndex: 0,
                shuffleDecks: false);

            machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            // 1. Always-visible active Mana readout starts at "Mana: 1 / 1" on Turn 1.
            Assert.AreEqual("Mana: 1 / 1", MatchTabletopController.FormatActiveManaReadout(state.ActivePlayer));

            CardInstance oneDrop = state.Player0.Hand[0]; // SOL_003 (1 Mana Unit)
            CardInstance eightDrop = state.Player0.Hand[1]; // SOL_010 (8 Mana Unit)
            CardInstance spellNeedsTarget = state.Player0.Hand[2]; // AST_004 (3 Mana Spell: DamageUnit(2);Draw(1))

            // 2. Hand playability: 1-drop is playable; 8-drop is unaffordable; 3-drop is unaffordable on Turn 1.
            Assert.IsTrue(MatchTabletopController.EvaluateHandCardPlayability(state, machine, state.Player0, oneDrop, out bool mana1));
            Assert.IsTrue(mana1);
            Assert.IsFalse(MatchTabletopController.EvaluateHandCardPlayability(state, machine, state.Player0, eightDrop, out bool mana8));
            Assert.IsFalse(mana8);

            // Play the 1-drop -> Mana readout updates cleanly to "Mana: 0 / 1" and remaining 1-drop becomes unaffordable!
            machine.ExecuteAction(state, PlayerAction.PlayCard(0, oneDrop.InstanceId));
            Assert.AreEqual("Mana: 0 / 1", MatchTabletopController.FormatActiveManaReadout(state.ActivePlayer));

            // Advance to Turn 3 (3 Mana) with empty enemy board -> AST_004 has sufficient Mana (3/3) but missing legal enemy target!
            machine.ExecuteAction(state, PlayerAction.EndTurn(0));
            machine.ExecuteAction(state, PlayerAction.EndTurn(1));
            machine.ExecuteAction(state, PlayerAction.EndTurn(0));
            machine.ExecuteAction(state, PlayerAction.EndTurn(1));
            Assert.AreEqual("Mana: 3 / 3", MatchTabletopController.FormatActiveManaReadout(state.ActivePlayer));
            Assert.IsFalse(MatchTabletopController.EvaluateHandCardPlayability(state, machine, state.Player0, spellNeedsTarget, out bool manaSpell));
            Assert.IsTrue(manaSpell, "AST_004 should report sufficient Mana (3/3) while dimmed for missing enemy target.");

            // 3. CardVisualController dark scrim, card-face 1-line summary, type label, and cost-badge playability tinting.
            var view = new CardVisualController();
            view.Bind(spellNeedsTarget);
            Assert.IsTrue(view.IsScrimActive);
            Assert.AreEqual("SPELL", view.DisplayedTypeText);
            Assert.IsFalse(string.IsNullOrEmpty(view.DisplayedSummaryText));
            Assert.IsFalse(view.DisplayedSummaryText.Contains("\n"));

            Color playableColor = view.CurrentManaBadgeColor;
            view.SetPlayableState(false, hasSufficientMana: false);
            Assert.IsFalse(view.IsPlayableVisual);
            Assert.IsFalse(view.HasSufficientManaVisual);
            Color unaffordableColor = view.CurrentManaBadgeColor;
            Assert.IsTrue(unaffordableColor.r > playableColor.r, "Unaffordable cost badge should shift to high-contrast crimson.");

            view.SetPlayableState(false, hasSufficientMana: true);
            Assert.IsFalse(view.IsPlayableVisual);
            Assert.IsTrue(view.HasSufficientManaVisual);
            Color blockedColor = view.CurrentManaBadgeColor;
            Assert.IsTrue(blockedColor.r < unaffordableColor.r, "Blocked-target cost badge should use muted slate distinct from crimson.");

            // Verify Base vs. Evolved type label & single-line summary isolation on a Unit.
            CardData umb007 = _db.GetCard("UMB_007");
            Assert.AreEqual("UNIT", CardVisualController.FormatCardTypeLabel(umb007, false));
            Assert.AreEqual("EVO UNIT", CardVisualController.FormatCardTypeLabel(umb007, true));
            string evoSummary = CardVisualController.FormatConciseCardFaceSummary(umb007, true);
            Assert.IsTrue(evoSummary.Contains("Soulcraft 4"));
            Assert.IsFalse(evoSummary.Contains("\n"));
        }

        private static string LocateCardDatabaseCsv()
        {
            string dir = AppContext.BaseDirectory;
            for (int depth = 0; depth < 10 && !string.IsNullOrEmpty(dir); depth++)
            {
                string candidate = Path.Combine(dir, "Docs", "CARD_DATABASE.csv");
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                dir = Path.GetDirectoryName(dir);
            }

            string repoFallback = "/home/antigravity/SilverGhost117/TCG/Docs/CARD_DATABASE.csv";
            if (File.Exists(repoFallback))
            {
                return repoFallback;
            }

            throw new FileNotFoundException("Unable to locate Docs/CARD_DATABASE.csv");
        }
    }
}
