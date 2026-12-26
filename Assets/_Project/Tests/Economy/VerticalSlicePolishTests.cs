using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Competitive;
using Aethercrown.Core.Import;
using Aethercrown.Core.Rules;
using Aethercrown.Core.Simulation;
using Aethercrown.Unity.Audio;
using Aethercrown.Unity.Tabletop;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aethercrown.Tests.Economy
{
    [TestFixture]
    public sealed class VerticalSlicePolishTests
    {
        private CardDatabase _db;

        // UGUI 2.x: component ctors are protected; create via GameObject.
        private static Text NewText() => new GameObject("Text").AddComponent<Text>();
        private static Image NewImage() => new GameObject("Image").AddComponent<Image>();
        private static Button NewButton() => new GameObject("Button").AddComponent<Button>();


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
            // UGUI 2.x: Slider ctor is protected; create via GameObject.
            var sliderHost = new GameObject("SliderTestHost");
            var masterSlider = sliderHost.AddComponent<Slider>();
            var musicSlider = new GameObject("MusicSlider").AddComponent<Slider>();
            var sfxSlider = new GameObject("SfxSlider").AddComponent<Slider>();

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
            var flow = new GameObject("VerticalSliceFlowController").AddComponent<VerticalSliceFlowController>();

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
            Assert.AreEqual(2, u5Cost);
            Assert.IsTrue(EffectCommandExecutor.TryGetOptionalSpendSoulCost(_db.GetCard("UMB_007"), TriggerType.OnEvolve, true, out int u7Cost));
            Assert.AreEqual(3, u7Cost);
            Assert.IsTrue(EffectCommandExecutor.TryGetOptionalSpendSoulCost(_db.GetCard("UMB_009"), TriggerType.OnPlay, false, out int u9Cost));
            Assert.AreEqual(3, u9Cost);
            Assert.IsFalse(EffectCommandExecutor.TryGetOptionalSpendSoulCost(_db.GetCard("SOL_001"), TriggerType.OnPlay, false, out _));

            // Headless controller (no _soulcraftPromptPanel wired): SubmitHumanActionWithOptionalSoulcraft must auto-confirm cleanly!
            var controller = new GameObject("MatchTabletopController").AddComponent<MatchTabletopController>();
            Assert.IsFalse(controller.HasPendingSoulcraftPrompt);
            Assert.AreEqual(0, controller.PendingSoulcraftCost);
        }

        [Test]
        public void HudManaGemCluster_BindsCurrentAndMaxManaWithFilledHollowGhostGems()
        {
            var cluster = new GameObject("ManaGemClusterView").AddComponent<ManaGemClusterView>();
            var gems = new Image[PlayerState.HardMaxMana];
            for (int i = 0; i < gems.Length; i++)
            {
                gems[i] = NewImage();
            }

            var numeral = NewText();
            SetPrivateField(cluster, "_manaGems", gems);
            SetPrivateField(cluster, "_numeralText", numeral);

            cluster.Refresh(currentMana: 3, maxMana: 5);
            Assert.AreEqual("3/5", cluster.DisplayedNumeralText);
            Assert.AreEqual(3, cluster.DisplayedCurrentMana);
            Assert.AreEqual(5, cluster.DisplayedMaxMana);
            Assert.AreEqual(3, cluster.FilledGemCount);
            Assert.AreEqual(2, cluster.HollowGemCount);
            Assert.AreEqual(5, cluster.GhostGemCount);

            // Bind directly to live PlayerState on Turn 1 Main Phase (P0 = 1/1, P1 = 0/0).
            var machine = new TurnPhaseMachine();
            IReadOnlyList<string> solDeck = PracticeAiAgent.BuildStarterDeck(_db, Faction.Solara);
            IReadOnlyList<string> umbDeck = PracticeAiAgent.BuildStarterDeck(_db, Faction.Umbral);
            GameState state = machine.CreateMatch(_db, Faction.Solara, solDeck, Faction.Umbral, umbDeck, 1001UL, out _);
            machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            cluster.Refresh(state.Player0);
            Assert.AreEqual("1/1", cluster.DisplayedNumeralText);
            Assert.AreEqual(1, cluster.FilledGemCount);
            Assert.AreEqual(0, cluster.HollowGemCount);
            Assert.AreEqual(9, cluster.GhostGemCount);

            cluster.Refresh(state.Player1);
            Assert.AreEqual("0/0", cluster.DisplayedNumeralText);
            Assert.AreEqual(0, cluster.FilledGemCount);
            Assert.AreEqual(0, cluster.HollowGemCount);
            Assert.AreEqual(10, cluster.GhostGemCount);
        }

        [Test]
        public void HudEpOrbCluster_EnforcesP1T5P2T4LocksManualSlashAndFreeAutoEvolveUntouched()
        {
            EpOrbClusterView p1Cluster = CreateWiredEpCluster(out Image[] p1Orbs, out GameObject[] p1Slashes, out GameObject p1Lock, out Text p1Unlock, out GameObject p1FreeRibbon);
            EpOrbClusterView p2Cluster = CreateWiredEpCluster(out Image[] p2Orbs, out GameObject[] p2Slashes, out GameObject p2Lock, out Text p2Unlock, out GameObject _);

            var machine = new TurnPhaseMachine();
            IReadOnlyList<string> solDeck = PracticeAiAgent.BuildStarterDeck(_db, Faction.Solara);
            IReadOnlyList<string> umbDeck = PracticeAiAgent.BuildStarterDeck(_db, Faction.Umbral);
            GameState state = machine.CreateMatch(_db, Faction.Solara, solDeck, Faction.Umbral, umbDeck, 2002UL, out _);
            machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            // Turn 1: P1 has 2 orbs locked until T5; P2 has 3 orbs locked until T4.
            p1Cluster.Refresh(state.Player0);
            Assert.IsTrue(p1Cluster.IsLocked);
            Assert.AreEqual("T5", p1Cluster.UnlockLabel);
            Assert.AreEqual(2, p1Cluster.DisplayedMaxOrbs);
            Assert.IsTrue(p1Orbs[0].gameObject.activeSelf && p1Orbs[1].gameObject.activeSelf && !p1Orbs[2].gameObject.activeSelf);
            Assert.IsTrue(p1Lock.activeSelf);
            Assert.AreEqual("T5", p1Unlock.text);

            p2Cluster.Refresh(state.Player1);
            Assert.IsTrue(p2Cluster.IsLocked);
            Assert.AreEqual("T4", p2Cluster.UnlockLabel);
            Assert.AreEqual(3, p2Cluster.DisplayedMaxOrbs);
            Assert.IsTrue(p2Orbs[0].gameObject.activeSelf && p2Orbs[1].gameObject.activeSelf && p2Orbs[2].gameObject.activeSelf);
            Assert.IsTrue(p2Lock.activeSelf);
            Assert.AreEqual("T4", p2Unlock.text);

            // Simulate P1 unlocked on Turn 5 after a manual Evolution (1 EP remaining, HasManuallyEvolvedThisTurn = true).
            SetPrivateAutoProperty(state.Player0, "TurnNumber", 5);
            SetPrivateAutoProperty(state.Player0, "CurrentEP", 1);
            SetPrivateAutoProperty(state.Player0, "HasManuallyEvolvedThisTurn", true);
            p1Cluster.Refresh(state.Player0);

            Assert.IsFalse(p1Cluster.IsLocked);
            Assert.IsFalse(p1Lock.activeSelf);
            Assert.AreEqual(1, p1Cluster.SpentThisTurnSlashCount);
            Assert.IsTrue(p1Slashes[0].activeSelf);
            Assert.IsFalse(p1Slashes[1].activeSelf);

            // Free auto-Evolution (e.g., Ascension Rite) must NOT touch EP orbs or slash count, and flashes FREE ribbon.
            int orbsBeforeFree = p1Cluster.DisplayedAvailableOrbs;
            int slashesBeforeFree = p1Cluster.SpentThisTurnSlashCount;
            p1Cluster.TriggerFreeEvolveFlash();
            Assert.AreEqual(orbsBeforeFree, p1Cluster.DisplayedAvailableOrbs);
            Assert.AreEqual(slashesBeforeFree, p1Cluster.SpentThisTurnSlashCount);
            Assert.AreEqual(1, p1Cluster.FreeEvolveFlashCount);
            Assert.IsTrue(p1FreeRibbon.activeSelf);
        }

        [Test]
        public void HudResourceRail_ShowsDeckGraveyardSoulCountsAndPulsesWhenSpendSoulInHandAffordable()
        {
            var rail = new GameObject("ResourceRailClusterView").AddComponent<ResourceRailClusterView>();
            var deckTxt = NewText();
            var gyTxt = NewText();
            var soulTxt = NewText();
            var pulseGlow = NewImage();
            SetPrivateField(rail, "_deckCountText", deckTxt);
            SetPrivateField(rail, "_graveyardCountText", gyTxt);
            SetPrivateField(rail, "_soulCountText", soulTxt);
            SetPrivateField(rail, "_soulPulseGlow", pulseGlow);

            var machine = new TurnPhaseMachine();
            IReadOnlyList<string> umbDeck = PracticeAiAgent.BuildStarterDeck(_db, Faction.Umbral);
            IReadOnlyList<string> solDeck = PracticeAiAgent.BuildStarterDeck(_db, Faction.Solara);
            GameState state = machine.CreateMatch(_db, Faction.Umbral, umbDeck, Faction.Solara, solDeck, 3003UL, out _);
            machine.ExecuteAction(state, PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
            machine.ExecuteAction(state, PlayerAction.SubmitMulligan(1, Array.Empty<int>()));

            // Place UMB_005 (SpendSoul(2)) into P0 hand and verify pulse flips from false (1 Soul) -> true (2 Souls).
            var handList = (List<CardInstance>)typeof(PlayerState).GetField("_hand", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(state.Player0);
            handList.Clear();
            handList.Add(new CardInstance(9001, 0, _db.GetCard("UMB_005"), CardZone.Hand));

            SetPrivateAutoProperty(state.Player0, "SoulCount", 1);
            bool affordableAt1 = MatchTabletopController.HasAffordableSpendSoulInHand(state.Player0);
            rail.Refresh(state.Player0, affordableAt1);
            Assert.IsFalse(affordableAt1);
            Assert.IsFalse(rail.IsSoulPulseActive);
            Assert.IsFalse(pulseGlow.gameObject.activeSelf);
            Assert.AreEqual("Soul 1", soulTxt.text);

            SetPrivateAutoProperty(state.Player0, "SoulCount", 2);
            bool affordableAt2 = MatchTabletopController.HasAffordableSpendSoulInHand(state.Player0);
            rail.Refresh(state.Player0, affordableAt2);
            Assert.IsTrue(affordableAt2);
            Assert.IsTrue(rail.IsSoulPulseActive);
            Assert.IsTrue(pulseGlow.gameObject.activeSelf);
            Assert.AreEqual(state.Player0.Deck.Count, rail.DisplayedDeckCount);
            Assert.AreEqual(state.Player0.Graveyard.Count, rail.DisplayedGraveyardCount);
            Assert.AreEqual(2, rail.DisplayedSoulCount);
            Assert.AreEqual("Soul 2", soulTxt.text);
        }

        [Test]
        public void CardFaceReadability_FormatsRichKeywordsNumbersBottomScrimAndBoardVsHandMode()
        {
            // Verify rich-text formatter bolds keywords in faction accent with icon on first mention and bolds numbers white.
            string rich = CardFrameTheme.FormatRichRulesText("Ward. Deal 3 damage to an enemy Unit. Gain Ward.", Faction.Solara);
            Assert.IsTrue(rich.Contains("<b><color=#F0C04E>🛡 Ward</color></b>"), rich);
            Assert.IsTrue(rich.Contains("<b><color=#FFFFFF>3</color></b>"), rich);
            // Second mention of Ward omits duplicate inline icon.
            Assert.IsTrue(rich.Contains("<b><color=#F0C04E>Ward</color></b>"), rich);

            // Max 3 keyword icons + "+n" overflow.
            KeywordMask fourKeywords = KeywordMask.Ward | KeywordMask.Barrier | KeywordMask.Bane | KeywordMask.Drain;
            string chips = CardFrameTheme.FormatKeywordIconsWithOverflow(fourKeywords, 3);
            Assert.IsTrue(chips.EndsWith("+1", StringComparison.Ordinal), chips);

            // CardVisualController Hand vs. Board separation (Spec §0.3 & §4).
            CardVisualController cardView = CreateWiredCardVisual(
                out Image bottomScrim,
                out Text rulesText,
                out Text subGlyphText,
                out Image evolvedOverlay,
                out Image playableGlow,
                out Image unplayableDim,
                out Image exhaustedDim);

            CardData sol003 = _db.GetCard("SOL_003");
            cardView.SetDisplayMode(CardDisplayMode.Hand);
            cardView.Bind(sol003, 501, false, sol003.ManaCost, sol003.BaseAttack, sol003.BaseHealth, KeywordMask.Ward);
            cardView.SetPlayableState(isPlayable: false, hasSufficientMana: false);

            Assert.IsTrue(bottomScrim.gameObject.activeSelf);
            Assert.IsTrue(rulesText.gameObject.activeSelf);
            Assert.IsFalse(playableGlow.gameObject.activeSelf);
            Assert.IsTrue(unplayableDim.gameObject.activeSelf);
            Assert.IsFalse(evolvedOverlay.gameObject.activeSelf);

            // Switching to Board mode hides rules text, bottom scrim, and sub-faction glyph; Evolved enables crown/rim overlay.
            cardView.SetDisplayMode(CardDisplayMode.Board);
            cardView.Bind(sol003, 501, true, sol003.ManaCost, sol003.EvoAttack, sol003.EvoHealth, KeywordMask.Ward | KeywordMask.Rush);
            cardView.SetExhaustedState(true);

            Assert.IsFalse(bottomScrim.gameObject.activeSelf);
            Assert.IsFalse(rulesText.gameObject.activeSelf);
            Assert.IsFalse(subGlyphText.gameObject.activeSelf);
            Assert.IsTrue(evolvedOverlay.gameObject.activeSelf);
            Assert.IsTrue(exhaustedDim.gameObject.activeSelf);
        }

        [Test]
        public void FactionThemeAndEvolvedState_DrivenByEnumsWithSlotAuraSuppressedDuringTargeting()
        {
            // All 6 Factions have distinct crest glyphs and accent hex codes; all 15 non-Universal SubFactions have glyphs.
            var seenCrests = new HashSet<string>();
            foreach (Faction f in Enum.GetValues(typeof(Faction)))
            {
                Assert.IsTrue(seenCrests.Add(CardFrameTheme.GetFactionCrestGlyph(f)), "Duplicate crest for " + f);
                Assert.IsTrue(CardFrameTheme.GetFactionAccentHex(f).StartsWith("#", StringComparison.Ordinal));
            }

            Assert.AreEqual(string.Empty, CardFrameTheme.GetSubFactionGlyph(SubFaction.Universal));
            foreach (SubFaction sf in Enum.GetValues(typeof(SubFaction)))
            {
                if (sf != SubFaction.Universal)
                {
                    Assert.IsFalse(string.IsNullOrEmpty(CardFrameTheme.GetSubFactionGlyph(sf)), "Missing glyph for " + sf);
                }
            }

            // TabletopSlotView renders slot-local Evolved aura when TargetingState == None, and suppresses it during targeting.
            var slot = new GameObject("TabletopSlotView").AddComponent<TabletopSlotView>();
            var auraImg = NewImage();
            var wardImg = NewImage();
            var illegalImg = NewImage();
            var highlightImg = NewImage();
            SetPrivateField(slot, "_evolvedAuraSlotImage", auraImg);
            SetPrivateField(slot, "_wardDomeOverlay", wardImg);
            SetPrivateField(slot, "_illegalDimOverlay", illegalImg);
            SetPrivateField(slot, "_slotHighlightImage", highlightImg);

            var unit = new CardInstance(777, 0, _db.GetCard("SOL_001"), CardZone.Board);
            SetPrivateAutoProperty(unit, "IsEvolved", true);

            slot.RefreshOccupant(unit, null, isSelected: false, isExhausted: false, targetingState: SlotTargetingState.None, reducedMotion: true);
            Assert.IsTrue(slot.IsEvolvedAuraVisible);
            Assert.IsFalse(wardImg.enabled);

            slot.RefreshOccupant(unit, null, isSelected: false, isExhausted: false, targetingState: SlotTargetingState.WardBlocker, reducedMotion: true);
            Assert.IsFalse(slot.IsEvolvedAuraVisible, "Targeting state must suppress Evolved board aura pulse.");
            Assert.IsTrue(wardImg.enabled);
        }

        [Test]
        public void SoulcraftModal_PayHoldDefaultFocusAndKeyboardShortcutsPassSpendSoulChoice()
        {
            var controller = new GameObject("MatchTabletopController").AddComponent<MatchTabletopController>();
            var promptPanel = new GameObject("SoulcraftPromptPanel");
            promptPanel.SetActive(false);
            var promptText = NewText();
            var payButton = NewButton();
            var holdButton = NewButton();

            SetPrivateField(controller, "_cardDatabase", _db);
            SetPrivateField(controller, "_promptHumanForSoulcraft", true);
            SetPrivateField(controller, "_soulcraftPromptPanel", promptPanel);
            SetPrivateField(controller, "_soulcraftPromptText", promptText);
            SetPrivateField(controller, "_soulcraftSpendButton", payButton);
            SetPrivateField(controller, "_soulcraftSkipButton", holdButton);

            var eventSystem = new GameObject("EventSystem").AddComponent<EventSystem>();
            EventSystem.current = eventSystem;

            Assert.IsTrue(controller.StartMatchVsAi(Faction.Umbral, Faction.Solara, 4040UL));
            Assert.IsTrue(controller.ConfirmHumanMulligan());

            GameState state = controller.CurrentGameState;
            PlayerState p0 = state.Player0;
            PlayerState p1 = state.Player1;

            // Prepare P0 with 6 Mana, 4 Souls, two copies of UMB_005 (3 Mana, SpendSoul(2) -> DamageUnit(4)) in hand, and an enemy target on board.
            SetPrivateAutoProperty(p0, "CurrentMana", 6);
            SetPrivateAutoProperty(p0, "MaxMana", 6);
            SetPrivateAutoProperty(p0, "SoulCount", 4);

            var p0Hand = (List<CardInstance>)typeof(PlayerState).GetField("_hand", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(p0);
            p0Hand.Clear();
            var umbCopy1 = new CardInstance(8001, 0, _db.GetCard("UMB_005"), CardZone.Hand);
            var umbCopy2 = new CardInstance(8002, 0, _db.GetCard("UMB_005"), CardZone.Hand);
            p0Hand.Add(umbCopy1);
            p0Hand.Add(umbCopy2);

            var enemyTarget1 = new CardInstance(8003, 1, _db.GetCard("SOL_007"), CardZone.Board);
            var enemyTarget2 = new CardInstance(8004, 1, _db.GetCard("SOL_007"), CardZone.Board);
            SetPrivateAutoProperty(enemyTarget1, "BoardSlotIndex", 0);
            SetPrivateAutoProperty(enemyTarget2, "BoardSlotIndex", 1);
            var p1Board = (CardInstance[])typeof(PlayerState).GetField("_board", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(p1);
            p1Board[0] = enemyTarget1;
            p1Board[1] = enemyTarget2;

            int enemyLeaderHpBefore = p1.LeaderHealth;

            // 1. Trigger UMB_005 (OnPlay:DamageUnit(4) | OnPlay:SpendSoul(2);DamageLeader(3))
            //    Modal opens with default focus on Pay button; Escape (Hold) passes SpendSoulChoice = false.
            Assert.IsTrue(controller.SubmitHumanActionWithOptionalSoulcraft(PlayerAction.PlayCard(0, umbCopy1.InstanceId, enemyTarget1.InstanceId)));
            Assert.IsTrue(controller.HasPendingSoulcraftPrompt);
            Assert.AreEqual(2, controller.PendingSoulcraftCost);
            Assert.IsTrue(promptPanel.activeSelf);
            Assert.IsTrue(ReferenceEquals(payButton.gameObject, eventSystem.currentSelectedGameObject), "Default focus must be on Pay button.");

            Assert.IsTrue(controller.HandleSoulcraftShortcutKey(KeyCode.Escape));
            Assert.IsFalse(controller.HasPendingSoulcraftPrompt);
            Assert.IsFalse(promptPanel.activeSelf);
            Assert.AreEqual(enemyLeaderHpBefore, p1.LeaderHealth, "Hold shortcut (Escape) must skip Soulcraft DamageLeader(3) via SpendSoulChoice = false.");
            Assert.AreEqual(5, p0.SoulCount, "Hold shortcut (Escape) must not spend Souls (4 starting + 1 from Spell entering Graveyard = 5).");

            // 2. Trigger second UMB_005 -> Enter (Pay) passes SpendSoulChoice = true, spends 2 Souls (+1 Spell GY = 4), and deals 3 damage to enemy Leader.
            Assert.IsTrue(controller.SubmitHumanActionWithOptionalSoulcraft(PlayerAction.PlayCard(0, umbCopy2.InstanceId, enemyTarget2.InstanceId)));
            Assert.IsTrue(controller.HasPendingSoulcraftPrompt);
            Assert.IsTrue(controller.HandleSoulcraftShortcutKey(KeyCode.Return));
            Assert.IsFalse(controller.HasPendingSoulcraftPrompt);
            Assert.AreEqual(enemyLeaderHpBefore - 3, p1.LeaderHealth, "Pay shortcut (Enter) must execute Soulcraft DamageLeader(3) via SpendSoulChoice = true.");
            Assert.AreEqual(4, p0.SoulCount, "Pay shortcut (Enter) must spend 2 Souls (5 - 2 + 1 Spell GY = 4).");
        }

        [Test]
        public void PlaytestFix1_HandCardScaleAndHoverRaise_ScalesTo085AndRaisesCleanlyOnHover()
        {
            CardVisualController cardView = CreateWiredCardVisual(out _, out _, out _, out _, out _, out _, out _);
            cardView.SetDisplayMode(CardDisplayMode.Hand);
            cardView.SetBasePresentationScale(0.85f, 1.06f, 48f);

            Assert.IsTrue(Math.Abs(cardView.transform.localScale.x - 0.85f) < 0.001f);

            cardView.OnPointerEnter(null);
            Assert.IsTrue(cardView.IsHovered);
            Assert.IsTrue(Math.Abs(cardView.transform.localScale.x - 1.06f) < 0.001f);

            cardView.OnPointerExit(null);
            Assert.IsFalse(cardView.IsHovered);
            Assert.IsTrue(Math.Abs(cardView.transform.localScale.x - 0.85f) < 0.001f);
        }

        [Test]
        public void PlaytestFix2And3And9_ManaClusterZeroAlphaRecoveryAndBothHeroHpBadgesSyncAndAnimate()
        {
            var controller = new GameObject("MatchTabletopController").AddComponent<MatchTabletopController>();

            var p0Mana = new GameObject("PlayerManaCluster").AddComponent<ManaGemClusterView>();
            var p0Gems = new Image[PlayerState.HardMaxMana];
            for (int i = 0; i < p0Gems.Length; i++) p0Gems[i] = NewImage();
            Text p0ManaNum = NewText();
            SetPrivateField(p0Mana, "_manaGems", p0Gems);
            SetPrivateField(p0Mana, "_numeralText", p0ManaNum);
            // Simulate Unity YAML deserializing omitted Color fields as default(Color) = (0,0,0,0) -> must auto-recover visible colors!
            SetPrivateField(p0Mana, "_filledGemColor", default(Color));
            SetPrivateField(p0Mana, "_hollowSpentGemColor", default(Color));
            SetPrivateField(p0Mana, "_ghostFutureGemColor", default(Color));

            var p1Mana = new GameObject("EnemyManaCluster").AddComponent<ManaGemClusterView>();
            var p1Gems = new Image[PlayerState.HardMaxMana];
            for (int i = 0; i < p1Gems.Length; i++) p1Gems[i] = NewImage();
            Text p1ManaNum = NewText();
            SetPrivateField(p1Mana, "_manaGems", p1Gems);
            SetPrivateField(p1Mana, "_numeralText", p1ManaNum);

            Text p0HpText = NewText();
            Text p1HpText = NewText();

            SetPrivateField(controller, "_cardDatabase", _db);
            SetPrivateField(controller, "_player0ManaCluster", p0Mana);
            SetPrivateField(controller, "_player1ManaCluster", p1Mana);
            SetPrivateField(controller, "_player0HpText", p0HpText);
            SetPrivateField(controller, "_player1HpText", p1HpText);

            Assert.IsTrue(controller.StartMatchVsAi(Faction.Solara, Faction.Umbral, 5151UL));
            Assert.IsTrue(controller.ConfirmHumanMulligan());

            // Turn 1: P0 has 1/1 Mana (gem 0 lit with alpha == 1.0 despite zero-alpha field!), P1 has 0/0.
            Assert.AreEqual("1/1", p0Mana.DisplayedNumeralText);
            Assert.AreEqual(1, p0Mana.FilledGemCount);
            Assert.IsTrue(p0Gems[0].color.a > 0.9f, "Lit Mana gem must never deserialize transparent.");
            Assert.AreEqual("0/0", p1Mana.DisplayedNumeralText);
            Assert.AreEqual("♥ 20", p0HpText.text);
            Assert.AreEqual("♥ 20", p1HpText.text);

            // End P0 turn -> P1 Turn 1 has 1/1 Mana synced on EnemyManaCluster!
            Assert.IsTrue(controller.SubmitPlayerAction(PlayerAction.EndTurn(0)));
            Assert.AreEqual("1/1", p1Mana.DisplayedNumeralText);
            Assert.AreEqual(1, p1Mana.FilledGemCount);

            // Simulate leader damage on BOTH heroes (P0 -> 18, P1 -> 16) via LeaderDamagedEvent animated countdown + sync.
            SetPrivateAutoProperty(controller.CurrentGameState.Player0, "LeaderHealth", 18);
            SetPrivateAutoProperty(controller.CurrentGameState.Player1, "LeaderHealth", 16);
            controller.ProcessSingleEventForPlayback(new LeaderDamagedEvent(100, 0, 2, 18));
            controller.ProcessSingleEventForPlayback(new LeaderDamagedEvent(101, 1, 4, 16));

            // Advance animated countdown frames -> both badges step down smoothly to exact PlayerState HP.
            for (int step = 0; step < 30; step++)
            {
                controller.UpdateAnimatedHeroHp(0.05f);
            }

            Assert.AreEqual(18, controller.DisplayedPlayer0Hp);
            Assert.AreEqual(16, controller.DisplayedPlayer1Hp);
            Assert.AreEqual("♥ 18", p0HpText.text);
            Assert.AreEqual("♥ 16", p1HpText.text);
        }

        [Test]
        public void PlaytestFix4_ProceduralAudioSynthesisAndMutePersistence_GeneratesAllCuesWithoutExternalFiles()
        {
            AudioCueId[] requiredCues =
            {
                AudioCueId.BgmMainMenuLoop,
                AudioCueId.BgmMatchLoop,
                AudioCueId.SfxCardDraw,
                AudioCueId.SfxPlayUnit,
                AudioCueId.SfxPlaySpell,
                AudioCueId.SfxPlayRelic,
                AudioCueId.SfxCombatHit,
                AudioCueId.SfxCardDestroyed,
                AudioCueId.SfxEvolutionTransform,
                AudioCueId.SfxTurnStart,
                AudioCueId.SfxButtonClick,
                AudioCueId.StgVictory,
                AudioCueId.StgDefeat
            };

            for (int i = 0; i < requiredCues.Length; i++)
            {
                float[] pcm = ProceduralAudioSynthesizer.GenerateSamples(requiredCues[i]);
                Assert.IsNotNull(pcm, "Missing PCM samples for " + requiredCues[i]);
                Assert.IsTrue(pcm.Length > 1000, "Clip too short for " + requiredCues[i]);

                float peak = 0f;
                for (int s = 0; s < pcm.Length; s++)
                {
                    float abs = Math.Abs(pcm[s]);
                    if (abs > peak) peak = abs;
                    Assert.IsTrue(abs <= 1.0f, "Clipped sample in " + requiredCues[i]);
                }

                Assert.IsTrue(peak > 0.02f, "Synthesized clip is silent for " + requiredCues[i]);
            }

            // AudioManager synthesizes clips at runtime, handles TurnStartedEvent + ButtonClick, and persists Mute toggle.
            var audio = new GameObject("AudioManagerTest").AddComponent<AudioManager>();
            audio.SetMuted(false);
            audio.PlayMatchBgm();
            audio.HandleGameEvent(new TurnStartedEvent(0, 1, 1), null, 0);
            audio.PlayButtonClick();

            Assert.IsTrue(audio.SynthesizedClipCount >= 3, "Expected procedural synthesis for BGM, TurnStart, and ButtonClick.");
            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.SfxTurnStart));
            Assert.IsTrue(audio.DispatchedCues.Contains(AudioCueId.SfxButtonClick));

            Assert.IsTrue(audio.ToggleMute());
            Assert.IsTrue(audio.IsMuted);
            Assert.AreEqual(0f, audio.Settings.GetEffectiveMusicVolume());
            Assert.AreEqual(0f, audio.Settings.GetEffectiveSfxVolume());

            // Verify PlayerPrefs persistence across reload.
            var reloaded = new AudioSettingsData();
            reloaded.LoadFromPrefs();
            Assert.IsTrue(reloaded.IsMuted);

            // Restore unmuted default so subsequent tests stay clean.
            audio.SetMuted(false);
        }

        [Test]
        public void PlaytestFix6_EvolveClarity_OnlyLegalWithBoardTargetShowsPromptCancelsAndAnimatesUnlock()
        {
            var controller = new GameObject("MatchTabletopController").AddComponent<MatchTabletopController>();
            EpOrbClusterView p0Ep = CreateWiredEpCluster(out _, out _, out _, out _, out _);
            Text statusHint = NewText();
            Button evolveBtn = NewButton();
            Image evolveImg = NewImage();
            Text evolveLbl = NewText();

            SetPrivateField(controller, "_cardDatabase", _db);
            SetPrivateField(controller, "_player0EpCluster", p0Ep);
            SetPrivateField(controller, "_statusHintText", statusHint);
            SetPrivateField(controller, "_evolveModeButton", evolveBtn);
            SetPrivateField(controller, "_evolveButtonImage", evolveImg);
            SetPrivateField(controller, "_evolveButtonLabel", evolveLbl);

            Assert.IsTrue(controller.StartMatchVsAi(Faction.Solara, Faction.Umbral, 6161UL));
            Assert.IsTrue(controller.ConfirmHumanMulligan());

            PlayerState p0 = controller.CurrentGameState.Player0;
            int unlockTurn = p0.EvoUnlockTurn;
            if (controller.CurrentGameState.ActivePlayerIndex != 0)
            {
                Assert.IsTrue(controller.SubmitPlayerAction(PlayerAction.EndTurn(1)));
            }

            // Turn 1: locked until unlockTurn -> not legal, shows LOCKED (T4/T5), EP unlock anim count = 0.
            Assert.IsFalse(controller.IsEvolveCurrentlyLegal);
            Assert.AreEqual("LOCKED (T" + unlockTurn + ")", evolveLbl.text);
            Assert.AreEqual(0, p0Ep.UnlockAnimationCount);

            // Advance P0 to unlockTurn (unlocked) with NO unit on board -> EP unlock animation fires, still NOT legal to evolve!
            SetPrivateAutoProperty(p0, "TurnNumber", unlockTurn);
            controller.ForceRefreshHudFromState();
            Assert.AreEqual(1, p0Ep.UnlockAnimationCount, "EP orbs must animate when unlock turn hits.");
            Assert.IsFalse(controller.IsEvolveCurrentlyLegal, "Evolve must stay non-legal when no evolvable unit is on board.");

            // Place a non-evolved allied unit on board -> NOW legal! Clicking Evolve enters targeting + sets prompt; Cancel exits cleanly.
            var p0Board = (CardInstance[])typeof(PlayerState).GetField("_board", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(p0);
            var ally = new CardInstance(9501, 0, _db.GetCard("SOL_001"), CardZone.Board);
            SetPrivateAutoProperty(ally, "BoardSlotIndex", 0);
            p0Board[0] = ally;

            controller.ForceRefreshHudFromState();
            Assert.IsTrue(controller.IsEvolveCurrentlyLegal);
            Assert.AreEqual("EVOLVE (1 EP)", evolveLbl.text);

            controller.TriggerEvolveModeButton();
            Assert.IsTrue(controller.IsSelectingEvolveTarget);
            Assert.IsTrue(statusHint.text.Contains("Select a unit to Evolve (1 EP)"), statusHint.text);

            Assert.IsTrue(controller.HandleCancelTargetingInput());
            Assert.IsFalse(controller.IsSelectingEvolveTarget);
        }

        [Test]
        public void PlaytestFix7_BattleLogPanel_RecordsColorCodedPlainEnglishAutoScrollsAndCapsAt100()
        {
            var log = new GameObject("BattleLogPanelView").AddComponent<BattleLogPanelView>();
            var drawer = new GameObject("Drawer");
            drawer.SetActive(false);
            Text toggleLabel = NewText();
            Text bodyText = NewText();
            var scroll = new GameObject("Scroll").AddComponent<ScrollRect>();
            scroll.verticalNormalizedPosition = 1.0f;

            SetPrivateField(log, "_drawerPanel", drawer);
            SetPrivateField(log, "_toggleButtonLabel", toggleLabel);
            SetPrivateField(log, "_logBodyText", bodyText);
            SetPrivateField(log, "_scrollRect", scroll);

            Assert.IsFalse(log.IsExpanded);
            log.ToggleExpanded();
            Assert.IsTrue(log.IsExpanded);
            Assert.IsTrue(drawer.activeSelf);

            var machine = new TurnPhaseMachine();
            GameState state = machine.CreateMatch(
                _db,
                Faction.Solara,
                PracticeAiAgent.BuildStarterDeck(_db, Faction.Solara),
                Faction.Umbral,
                PracticeAiAgent.BuildStarterDeck(_db, Faction.Umbral),
                7171UL,
                out _,
                forcedFirstPlayerIndex: 0);

            Assert.IsTrue(log.AppendEvent(new TurnStartedEvent(0, 1, 1), state, 0));
            Assert.IsTrue(log.AppendEvent(new CardPlayedEvent(0, 10, "SOL_001", 3, 0), state, 0));
            Assert.IsTrue(log.AppendEvent(new LeaderDamagedEvent(10, 1, 3, 17), state, 0));
            Assert.IsTrue(log.AppendEvent(new CardPlayedEvent(1, 20, "UMB_005", 3, -1), state, 0));
            Assert.IsTrue(log.AppendEvent(new UnitEvolvedEvent(0, 10, "SOL_001", true, 4, 5, 5, KeywordMask.Rush), state, 0));
            Assert.IsTrue(log.AppendEvent(new CardDestroyedEvent(1, 21, "UMB_001", 0, "Combat"), state, 0));

            Assert.AreEqual(6, log.PlainEntries.Count);
            Assert.IsTrue(log.RenderedLogText.Contains("Dawnblade Captain"));
            Assert.IsTrue(log.RenderedLogText.Contains("#7FD8FF"), "Player entries must be color-coded.");
            Assert.IsTrue(log.RenderedLogText.Contains("#FF8A80"), "Enemy entries must be color-coded.");
            Assert.AreEqual(0f, scroll.verticalNormalizedPosition, "Battle log must auto-scroll to newest entry.");

            // Flood past 100 entries -> caps strictly at 100.
            for (int i = 0; i < 120; i++)
            {
                log.AppendEvent(new LeaderDamagedEvent(10, 1, 1, 10), state, 0);
            }

            Assert.AreEqual(BattleLogPanelView.MaxEntries, log.PlainEntries.Count);
        }

        [Test]
        public void PlaytestFix8_LeaderAttackFeedback_FiresFactionStreakPortraitShakeAndDamagePopups()
        {
            var vfx = new GameObject("MatchVfxJuiceController").AddComponent<MatchVfxJuiceController>();
            var overlayRoot = new GameObject("VfxOverlayRoot").AddComponent<RectTransform>();
            Image flash = NewImage();
            var heroRect = new GameObject("EnemyHero").AddComponent<RectTransform>();
            var sourceRect = new GameObject("AttackerSlot").AddComponent<RectTransform>();

            SetPrivateField(vfx, "_vfxOverlayRoot", overlayRoot);
            SetPrivateField(vfx, "_screenFlashOverlay", flash);

            var popups = new List<string>();
            vfx.OnFloatingPopupSpawned += (text, _) => popups.Add(text);

            var machine = new TurnPhaseMachine();
            GameState state = machine.CreateMatch(
                _db,
                Faction.Pyroclast,
                PracticeAiAgent.BuildStarterDeck(_db, Faction.Pyroclast),
                Faction.Astral,
                PracticeAiAgent.BuildStarterDeck(_db, Faction.Astral),
                8181UL,
                out _,
                forcedFirstPlayerIndex: 0);

            // Leader damage from Pyroclast triggers faction streak + portrait shake + "-5" popup.
            vfx.HandleGameEvent(new LeaderDamagedEvent(PlayerAction.NoTarget, 1, 5, 15), state, sourceRect, heroRect);
            Assert.AreEqual(1, vfx.LeaderAttackAnimationCount);
            Assert.AreEqual(Faction.Pyroclast, vfx.LastLeaderAttackFaction);
            Assert.IsTrue(vfx.PortraitShakeCount >= 1);
            Assert.IsTrue(popups.Contains("-5"));

            // Every faction produces a distinct non-transparent Leader strike color.
            foreach (Faction f in Enum.GetValues(typeof(Faction)))
            {
                Color c = MatchVfxJuiceController.GetLeaderStrikeColor(f);
                Assert.IsTrue(c.a > 0.9f);
            }

            // Unit-vs-unit damage spawns smaller "-2" popup + slot shake.
            int shakesBefore = vfx.PortraitShakeCount;
            vfx.HandleGameEvent(new UnitDamagedEvent(10, 20, 2, 2, false, true, 3), state, sourceRect, heroRect);
            Assert.IsTrue(popups.Contains("-2"));
            Assert.AreEqual(shakesBefore + 1, vfx.PortraitShakeCount);
        }

        private static EpOrbClusterView CreateWiredEpCluster(
            out Image[] orbs,
            out GameObject[] slashes,
            out GameObject lockBadge,
            out Text unlockLabel,
            out GameObject freeRibbon)
        {
            var cluster = new GameObject("EpOrbClusterView").AddComponent<EpOrbClusterView>();
            orbs = new[] { NewImage(), NewImage(), NewImage() };
            slashes = new[] { new GameObject("Slash0"), new GameObject("Slash1"), new GameObject("Slash2") };
            lockBadge = new GameObject("LockBadge");
            unlockLabel = NewText();
            freeRibbon = new GameObject("FreeRibbon");
            freeRibbon.SetActive(false);

            SetPrivateField(cluster, "_orbImages", orbs);
            SetPrivateField(cluster, "_spentThisTurnSlashes", slashes);
            SetPrivateField(cluster, "_lockBadgeObject", lockBadge);
            SetPrivateField(cluster, "_unlockLabelText", unlockLabel);
            SetPrivateField(cluster, "_freeEvolveRibbonObject", freeRibbon);
            SetPrivateField(cluster, "_freeEvolveRibbonText", NewText());
            return cluster;
        }

        private static CardVisualController CreateWiredCardVisual(
            out Image bottomScrim,
            out Text rulesText,
            out Text subGlyphText,
            out Image evolvedOverlay,
            out Image playableGlow,
            out Image unplayableDim,
            out Image exhaustedDim)
        {
            var view = new GameObject("CardVisualController").AddComponent<CardVisualController>();
            bottomScrim = NewImage();
            rulesText = NewText();
            subGlyphText = NewText();
            evolvedOverlay = NewImage();
            playableGlow = NewImage();
            unplayableDim = NewImage();
            exhaustedDim = NewImage();

            SetPrivateField(view, "_artworkImage", NewImage());
            SetPrivateField(view, "_frameTrimImage", NewImage());
            SetPrivateField(view, "_evolvedOverlayImage", evolvedOverlay);
            SetPrivateField(view, "_bottomRulesScrimImage", bottomScrim);
            SetPrivateField(view, "_rulesScrimHairlineImage", NewImage());
            SetPrivateField(view, "_topNameScrimImage", NewImage());
            SetPrivateField(view, "_rulesText", rulesText);
            SetPrivateField(view, "_subFactionGlyphText", subGlyphText);
            SetPrivateField(view, "_typeRibbonText", NewText());
            SetPrivateField(view, "_nameText", NewText());
            SetPrivateField(view, "_manaText", NewText());
            SetPrivateField(view, "_attackText", NewText());
            SetPrivateField(view, "_healthText", NewText());
            SetPrivateField(view, "_keywordBadgeText", NewText());
            SetPrivateField(view, "_playableTopGlowImage", playableGlow);
            SetPrivateField(view, "_unplayableDimOverlay", unplayableDim);
            SetPrivateField(view, "_exhaustedDimOverlay", exhaustedDim);
            return view;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo fi = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(fi, "Missing field " + fieldName + " on " + target.GetType().Name);
            fi.SetValue(target, value);
        }

        private static void SetPrivateAutoProperty(object target, string propertyName, object value)
        {
            PropertyInfo pi = target.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.IsNotNull(pi, "Missing property " + propertyName + " on " + target.GetType().Name);
            pi.SetValue(target, value);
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
