using System;
using System.Collections.Generic;
using System.Globalization;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Competitive;
using Aethercrown.Core.Deck;
using Aethercrown.Core.Simulation;
using Aethercrown.Unity.Audio;
using Aethercrown.Unity.Economy;
using Aethercrown.Unity.Economy.Storefront;
using UnityEngine;
using UnityEngine.UI;

namespace Aethercrown.Unity.Tabletop
{
    /// <summary>
    /// High-level screen states for the complete Aethercrown playable vertical slice.
    /// </summary>
    public enum VerticalSliceScreen
    {
        MainMenu = 0,
        DeckSelect = 1,
        PackOpening = 2,
        Settings = 3,
        Mulligan = 4,
        MatchTabletop = 5,
        MatchResult = 6
    }

    /// <summary>
    /// Presentation-only end-to-end flow controller for Match.unity:
    /// Main Menu ("Play vs. AI", "Deck Select (5 Factions)", "Open Packs", "Settings")
    /// -&gt; Mulligan (0-3) -&gt; Match Tabletop (EP orb click-to-evolve + Inspector + 1-ply AI)
    /// -&gt; Victory/Defeat ("Rematch" / "Main Menu").
    /// </summary>
    public sealed class VerticalSliceFlowController : MonoBehaviour
    {
        private static readonly Faction[] PlayableFactions =
        {
            Faction.Solara,
            Faction.Umbral,
            Faction.Sylvan,
            Faction.Pyroclast,
            Faction.Astral
        };

        [Header("Core Scene Controllers")]
        [SerializeField] private MatchTabletopController _matchController = null;
        [SerializeField] private AudioManager _audioManager = null;
        [SerializeField] private PackRevealController _packRevealController = null;
        [SerializeField] private PackOddsDisclosureView _packOddsDisclosureView = null;
        [SerializeField] private CardVisualController _cardViewPrefab = null;

        [Header("Screen Root Panels")]
        [SerializeField] private GameObject _mainMenuPanel = null;
        [SerializeField] private GameObject _deckSelectPanel = null;
        [SerializeField] private GameObject _packOpeningPanel = null;
        [SerializeField] private GameObject _settingsPanel = null;
        [SerializeField] private GameObject _mulliganOverlayPanel = null;
        [SerializeField] private GameObject _matchTabletopPanel = null;
        [SerializeField] private GameObject _victoryDefeatOverlayPanel = null;

        [Header("Main Menu Buttons")]
        [SerializeField] private Button _playVsAiButton = null;
        [SerializeField] private Button _deckSelectButton = null;
        [SerializeField] private Button _openPacksButton = null;
        [SerializeField] private Button _settingsButton = null;

        [Header("Deck Select (5 Factions)")]
        [SerializeField] private Button _selectSolaraButton = null;
        [SerializeField] private Button _selectUmbralButton = null;
        [SerializeField] private Button _selectSylvanButton = null;
        [SerializeField] private Button _selectPyroclastButton = null;
        [SerializeField] private Button _selectAstralButton = null;
        [SerializeField] private Button _cycleAiFactionButton = null;
        [SerializeField] private Button _deckStartMatchButton = null;
        [SerializeField] private Button _deckBackButton = null;
        [SerializeField] private Text _deckSummaryText = null;
        [SerializeField] private Text _aiFactionText = null;

        [Header("Pack Opening UI")]
        [SerializeField] private Button _openOnePackButton = null;
        [SerializeField] private Button _buyTenPacksMockButton = null;
        [SerializeField] private Button _toggleOddsButton = null;
        [SerializeField] private Button _packBackButton = null;
        [SerializeField] private Text _packWalletText = null;

        [Header("Settings UI")]
        [SerializeField] private Slider _masterVolumeSlider = null;
        [SerializeField] private Slider _musicVolumeSlider = null;
        [SerializeField] private Slider _sfxVolumeSlider = null;
        [SerializeField] private Button _settingsBackButton = null;

        [Header("Mulligan (0-3) UI")]
        [SerializeField] private RectTransform _mulliganCardsContainer = null;
        [SerializeField] private Text _mulliganHintText = null;
        [SerializeField] private Button _confirmMulliganButton = null;

        [Header("Victory / Defeat Overlay")]
        [SerializeField] private Text _resultHeadlineText = null;
        [SerializeField] private Text _resultReasonText = null;
        [SerializeField] private Button _rematchButton = null;
        [SerializeField] private Button _resultMainMenuButton = null;

        private readonly List<CardVisualController> _mulliganViews = new List<CardVisualController>(3);

        private VerticalSliceScreen _currentScreen = VerticalSliceScreen.MainMenu;
        private Faction _selectedPlayerFaction = Faction.Solara;
        private Faction _selectedAiFaction = Faction.Umbral;
        private int _aiFactionIndex = 1;
        private bool _oddsVisible = true;

        private PlayerCollectionState _localAccount;
        private PackOpeningService _packService;
        private LocalMockStorefrontProvider _mockStorefront;

        /// <summary>Gets the currently active vertical slice screen.</summary>
        public VerticalSliceScreen CurrentScreen => _currentScreen;

        /// <summary>Gets the player's currently selected faction deck.</summary>
        public Faction SelectedPlayerFaction => _selectedPlayerFaction;

        /// <summary>Gets the AI opponent's currently selected faction deck.</summary>
        public Faction SelectedAiFaction => _selectedAiFaction;

        /// <summary>Gets the local playtest player collection and pack wallet.</summary>
        public PlayerCollectionState LocalAccount => _localAccount;

        private void Awake()
        {
            WireUiListeners();
        }

        private void Start()
        {
            InitializeEconomyServices();

            if (_audioManager != null)
            {
                _audioManager.BindSliders(_masterVolumeSlider, _musicVolumeSlider, _sfxVolumeSlider);
            }

            if (_matchController != null)
            {
                _matchController.OnMatchEnded += HandleMatchEnded;
                _matchController.OnMulliganCompleted += HandleMulliganCompleted;
            }

            if (_packRevealController != null)
            {
                _packRevealController.OnEpicPullRevealed += HandleEpicPullRevealed;
                _packRevealController.OnLegendaryPullRevealed += HandleLegendaryPullRevealed;
            }

            RefreshDeckSelectionSummary();
            RefreshPackWalletUi();
            ShowScreen(VerticalSliceScreen.MainMenu);
        }

        private void OnDestroy()
        {
            UnwireUiListeners();

            if (_matchController != null)
            {
                _matchController.OnMatchEnded -= HandleMatchEnded;
                _matchController.OnMulliganCompleted -= HandleMulliganCompleted;
            }

            if (_packRevealController != null)
            {
                _packRevealController.OnEpicPullRevealed -= HandleEpicPullRevealed;
                _packRevealController.OnLegendaryPullRevealed -= HandleLegendaryPullRevealed;
            }
        }

        /// <summary>Transitions to <see cref="VerticalSliceScreen.MainMenu"/> and starts menu BGM.</summary>
        public void ShowMainMenu()
        {
            ShowScreen(VerticalSliceScreen.MainMenu);
        }

        /// <summary>Transitions to the 5-Faction Deck Select screen.</summary>
        public void ShowDeckSelect()
        {
            RefreshDeckSelectionSummary();
            ShowScreen(VerticalSliceScreen.DeckSelect);
        }

        /// <summary>Transitions to the Pack Opening &amp; Odds Compliance screen.</summary>
        public void ShowPackOpening()
        {
            InitializeEconomyServices();
            RefreshPackWalletUi();
            ShowScreen(VerticalSliceScreen.PackOpening);
        }

        /// <summary>Transitions to the Audio Settings screen.</summary>
        public void ShowSettings()
        {
            if (_audioManager != null)
            {
                _audioManager.BindSliders(_masterVolumeSlider, _musicVolumeSlider, _sfxVolumeSlider);
            }

            ShowScreen(VerticalSliceScreen.Settings);
        }

        /// <summary>Selects one of the 5 playable factions and updates DeckValidator status.</summary>
        public void SelectPlayerFaction(Faction faction)
        {
            _selectedPlayerFaction = faction;
            RefreshDeckSelectionSummary();
        }

        /// <summary>Cycles the AI opponent faction across the 5 factions.</summary>
        public void CycleAiFaction()
        {
            _aiFactionIndex = (_aiFactionIndex + 1) % PlayableFactions.Length;
            _selectedAiFaction = PlayableFactions[_aiFactionIndex];
            RefreshDeckSelectionSummary();
        }

        /// <summary>Starts a Practice vs. AI match with the selected factions and enters Mulligan (0–3).</summary>
        public bool StartMatchVsAi()
        {
            if (_matchController == null)
            {
                return false;
            }

            if (!_matchController.StartMatchVsAi(_selectedPlayerFaction, _selectedAiFaction))
            {
                return false;
            }

            if (_matchController.CurrentGameState != null &&
                _matchController.CurrentGameState.CurrentPhase == TurnPhase.Mulligan)
            {
                PopulateMulliganOverlay();
                ShowScreen(VerticalSliceScreen.Mulligan);
            }
            else
            {
                ShowScreen(VerticalSliceScreen.MatchTabletop);
            }

            return true;
        }

        /// <summary>Confirms the human player's 0–3 Mulligan selections and opens the Match Tabletop.</summary>
        public void ConfirmMulligan()
        {
            if (_matchController == null)
            {
                return;
            }

            if (_matchController.ConfirmHumanMulligan())
            {
                ClearMulliganViews();
                ShowScreen(VerticalSliceScreen.MatchTabletop);
            }
        }

        /// <summary>Opens 1 Ascension Pack from the local playtest account and drives foil/audio reveals.</summary>
        public PackOpeningResult OpenOnePack()
        {
            InitializeEconomyServices();
            if (_packService == null || _localAccount == null)
            {
                return PackOpeningResult.Failed("PackOpeningService unavailable (CardDatabase not loaded).");
            }

            AudioManager audio = ResolveAudioManager();
            if (audio != null)
            {
                audio.PlayPackOpen();
            }

            PackOpeningResult result = _packService.OpenPack(_localAccount);
            if (_packRevealController != null)
            {
                string disclosureNote = _mockStorefront != null
                    ? _mockStorefront.ComplianceMetadata.AiArtDisclosureStatement
                    : null;
                _packRevealController.DisplayPackResult(result, _localAccount, disclosureNote);
            }

            RefreshPackWalletUi();
            return result;
        }

        /// <summary>Purchases a mock 10-pack bundle through LocalMockStorefrontProvider + IdempotentEntitlementService.</summary>
        public void BuyTenPacksMock()
        {
            InitializeEconomyServices();
            if (_mockStorefront == null)
            {
                return;
            }

            _mockStorefront.InitiatePurchase("packs_10");
            RefreshPackWalletUi();
        }

        /// <summary>Switches active panels to display <paramref name="screen"/>.</summary>
        public void ShowScreen(VerticalSliceScreen screen)
        {
            _currentScreen = screen;

            SetPanelActive(_mainMenuPanel, screen == VerticalSliceScreen.MainMenu);
            SetPanelActive(_deckSelectPanel, screen == VerticalSliceScreen.DeckSelect);
            SetPanelActive(_packOpeningPanel, screen == VerticalSliceScreen.PackOpening);
            SetPanelActive(_settingsPanel, screen == VerticalSliceScreen.Settings);
            SetPanelActive(
                _matchTabletopPanel,
                screen == VerticalSliceScreen.Mulligan ||
                screen == VerticalSliceScreen.MatchTabletop ||
                screen == VerticalSliceScreen.MatchResult);
            SetPanelActive(_mulliganOverlayPanel, screen == VerticalSliceScreen.Mulligan);
            SetPanelActive(_victoryDefeatOverlayPanel, screen == VerticalSliceScreen.MatchResult);

            AudioManager audio = ResolveAudioManager();
            if (audio != null &&
                (screen == VerticalSliceScreen.MainMenu ||
                 screen == VerticalSliceScreen.DeckSelect ||
                 screen == VerticalSliceScreen.PackOpening ||
                 screen == VerticalSliceScreen.Settings))
            {
                if (audio.ActiveBgmCue != AudioCueId.BgmMainMenuLoop)
                {
                    audio.PlayMainMenuBgm();
                }
            }
        }

        /// <summary>Displays the Victory/Defeat/Draw overlay for a finished match.</summary>
        public void HandleMatchEnded(MatchResult result, string reason)
        {
            if (_resultHeadlineText != null)
            {
                switch (result)
                {
                    case MatchResult.Player1Win:
                        _resultHeadlineText.text = "VICTORY!";
                        break;
                    case MatchResult.Player2Win:
                        _resultHeadlineText.text = "DEFEAT";
                        break;
                    default:
                        _resultHeadlineText.text = "DRAW";
                        break;
                }
            }

            if (_resultReasonText != null)
            {
                _resultReasonText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} vs. AI ({1}) — {2}",
                    _selectedPlayerFaction,
                    _selectedAiFaction,
                    string.IsNullOrEmpty(reason) ? result.ToString() : reason);
            }

            ShowScreen(VerticalSliceScreen.MatchResult);
        }

        private void HandleMulliganCompleted()
        {
            ClearMulliganViews();
            if (_currentScreen == VerticalSliceScreen.Mulligan)
            {
                ShowScreen(VerticalSliceScreen.MatchTabletop);
            }
        }

        private void HandleEpicPullRevealed(PackCardPull pull, CardVisualController view)
        {
            AudioManager audio = ResolveAudioManager();
            if (audio != null)
            {
                audio.PlayPackRarityReveal(Rarity.Epic);
            }
        }

        private void HandleLegendaryPullRevealed(PackCardPull pull, CardVisualController view)
        {
            AudioManager audio = ResolveAudioManager();
            if (audio != null)
            {
                audio.PlayPackRarityReveal(Rarity.Legendary);
            }
        }

        private void HandleToggleOddsClicked()
        {
            _oddsVisible = !_oddsVisible;
            if (_packOddsDisclosureView != null)
            {
                _packOddsDisclosureView.SetVisible(_oddsVisible);
            }
        }

        private void PopulateMulliganOverlay()
        {
            ClearMulliganViews();
            if (_matchController == null || _mulliganCardsContainer == null || _cardViewPrefab == null)
            {
                return;
            }

            IReadOnlyList<CardInstance> hand = _matchController.GetHumanOpeningHand();
            for (int i = 0; i < hand.Count; i++)
            {
                CardInstance card = hand[i];
                CardVisualController view = Instantiate(_cardViewPrefab, _mulliganCardsContainer, false);
                view.Bind(card, HandleMulliganCardClicked, _matchController.InspectCard);
                view.SetSelected(_matchController.IsSelectedForMulligan(card.InstanceId));
                _mulliganViews.Add(view);
            }

            UpdateMulliganHint();
        }

        private void HandleMulliganCardClicked(int cardInstanceId)
        {
            if (_matchController == null)
            {
                return;
            }

            _matchController.ToggleMulliganSelection(cardInstanceId);
            for (int i = 0; i < _mulliganViews.Count; i++)
            {
                CardVisualController view = _mulliganViews[i];
                if (view != null)
                {
                    view.SetSelected(_matchController.IsSelectedForMulligan(view.BoundInstanceId));
                }
            }

            UpdateMulliganHint();
        }

        private void UpdateMulliganHint()
        {
            if (_mulliganHintText == null || _matchController == null)
            {
                return;
            }

            int count = _matchController.SelectedMulliganIds.Count;
            _mulliganHintText.text = string.Format(
                CultureInfo.InvariantCulture,
                "Click 0–3 opening cards to replace ({0}/3 selected), then click Confirm Mulligan.",
                count);
        }

        private void ClearMulliganViews()
        {
            for (int i = 0; i < _mulliganViews.Count; i++)
            {
                if (_mulliganViews[i] != null)
                {
                    Destroy(_mulliganViews[i].gameObject);
                }
            }

            _mulliganViews.Clear();
        }

        private void RefreshDeckSelectionSummary()
        {
            if (_aiFactionText != null)
            {
                _aiFactionText.text = "AI Opponent: " + _selectedAiFaction;
            }

            if (_deckSummaryText == null)
            {
                return;
            }

            CardDatabase db = _matchController != null ? _matchController.EnsureCardDatabaseLoaded() : null;
            if (db == null || db.Count == 0)
            {
                _deckSummaryText.text = "Selected Faction: " + _selectedPlayerFaction + " (Database loading...)";
                return;
            }

            IReadOnlyList<string> deck = PracticeAiAgent.BuildStarterDeck(db, _selectedPlayerFaction);
            DeckValidationResult validation = DeckValidator.Validate(_selectedPlayerFaction, deck, db);
            string legality = validation.IsValid ? "LEGAL (40/40)" : ("INVALID: " + string.Join("; ", validation.Errors));

            _deckSummaryText.text = string.Format(
                CultureInfo.InvariantCulture,
                "Selected Deck: {0} Starter\nDeck Status: {1}\n30 {0} Cards + 10 Neutral Core Cards",
                _selectedPlayerFaction,
                legality);
        }

        private void InitializeEconomyServices()
        {
            if (_localAccount == null)
            {
                _localAccount = new PlayerCollectionState("local_playtester", initialGold: 1000, initialDust: 400, initialUnopenedPacks: 5);
            }

            if (_mockStorefront == null)
            {
                StoreProductCatalog catalog = StoreProductCatalog.CreateDefaultCatalog();
                var verifier = new IdempotentEntitlementService(catalog);
                _mockStorefront = new LocalMockStorefrontProvider();
                _mockStorefront.Initialize(catalog, verifier, _localAccount);
            }

            if (_packService == null && _matchController != null)
            {
                CardDatabase db = _matchController.EnsureCardDatabaseLoaded();
                if (db != null && db.Count > 0)
                {
                    _packService = new PackOpeningService(db);
                }
            }

            if (_packOddsDisclosureView != null)
            {
                _packOddsDisclosureView.Refresh(
                    _localAccount,
                    _mockStorefront != null ? _mockStorefront.ComplianceMetadata.AiArtDisclosureStatement : null);
            }
        }

        private void RefreshPackWalletUi()
        {
            if (_packWalletText != null && _localAccount != null)
            {
                _packWalletText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Packs: {0}  |  Gold: {1}  |  Dust: {2}  |  Pity (E {3}/10, L {4}/30)",
                    _localAccount.UnopenedPackCount,
                    _localAccount.GoldBalance,
                    _localAccount.DustBalance,
                    _localAccount.PacksSinceLastEpic,
                    _localAccount.PacksSinceLastLegendary);
            }

            if (_packOddsDisclosureView != null && _localAccount != null)
            {
                _packOddsDisclosureView.Refresh(
                    _localAccount,
                    _mockStorefront != null ? _mockStorefront.ComplianceMetadata.AiArtDisclosureStatement : null);
            }
        }

        private AudioManager ResolveAudioManager()
        {
            return _audioManager != null ? _audioManager : AudioManager.Instance;
        }

        private static void SetPanelActive(GameObject panel, bool active)
        {
            if (panel != null)
            {
                panel.SetActive(active);
            }
        }

        private void PlayUiClick()
        {
            AudioManager audio = ResolveAudioManager();
            if (audio != null)
            {
                audio.PlayButtonClick();
            }
        }

        private void HandlePlayVsAiClicked() { PlayUiClick(); StartMatchVsAi(); }
        private void HandleSelectSolaraClicked() { PlayUiClick(); SelectPlayerFaction(Faction.Solara); }
        private void HandleSelectUmbralClicked() { PlayUiClick(); SelectPlayerFaction(Faction.Umbral); }
        private void HandleSelectSylvanClicked() { PlayUiClick(); SelectPlayerFaction(Faction.Sylvan); }
        private void HandleSelectPyroclastClicked() { PlayUiClick(); SelectPlayerFaction(Faction.Pyroclast); }
        private void HandleSelectAstralClicked() { PlayUiClick(); SelectPlayerFaction(Faction.Astral); }
        private void HandleOpenOnePackClicked() { PlayUiClick(); OpenOnePack(); }

        private void WireUiListeners()
        {
            if (_playVsAiButton != null) _playVsAiButton.onClick.AddListener(HandlePlayVsAiClicked);
            if (_deckSelectButton != null) _deckSelectButton.onClick.AddListener(ShowDeckSelect);
            if (_openPacksButton != null) _openPacksButton.onClick.AddListener(ShowPackOpening);
            if (_settingsButton != null) _settingsButton.onClick.AddListener(ShowSettings);

            if (_selectSolaraButton != null) _selectSolaraButton.onClick.AddListener(HandleSelectSolaraClicked);
            if (_selectUmbralButton != null) _selectUmbralButton.onClick.AddListener(HandleSelectUmbralClicked);
            if (_selectSylvanButton != null) _selectSylvanButton.onClick.AddListener(HandleSelectSylvanClicked);
            if (_selectPyroclastButton != null) _selectPyroclastButton.onClick.AddListener(HandleSelectPyroclastClicked);
            if (_selectAstralButton != null) _selectAstralButton.onClick.AddListener(HandleSelectAstralClicked);
            if (_cycleAiFactionButton != null) _cycleAiFactionButton.onClick.AddListener(CycleAiFaction);
            if (_deckStartMatchButton != null) _deckStartMatchButton.onClick.AddListener(HandlePlayVsAiClicked);
            if (_deckBackButton != null) _deckBackButton.onClick.AddListener(ShowMainMenu);

            if (_openOnePackButton != null) _openOnePackButton.onClick.AddListener(HandleOpenOnePackClicked);
            if (_buyTenPacksMockButton != null) _buyTenPacksMockButton.onClick.AddListener(BuyTenPacksMock);
            if (_toggleOddsButton != null) _toggleOddsButton.onClick.AddListener(HandleToggleOddsClicked);
            if (_packBackButton != null) _packBackButton.onClick.AddListener(ShowMainMenu);

            if (_settingsBackButton != null) _settingsBackButton.onClick.AddListener(ShowMainMenu);
            if (_confirmMulliganButton != null) _confirmMulliganButton.onClick.AddListener(ConfirmMulligan);
            if (_rematchButton != null) _rematchButton.onClick.AddListener(HandlePlayVsAiClicked);
            if (_resultMainMenuButton != null) _resultMainMenuButton.onClick.AddListener(ShowMainMenu);
        }

        private void UnwireUiListeners()
        {
            if (_playVsAiButton != null) _playVsAiButton.onClick.RemoveListener(HandlePlayVsAiClicked);
            if (_deckSelectButton != null) _deckSelectButton.onClick.RemoveListener(ShowDeckSelect);
            if (_openPacksButton != null) _openPacksButton.onClick.RemoveListener(ShowPackOpening);
            if (_settingsButton != null) _settingsButton.onClick.RemoveListener(ShowSettings);

            if (_selectSolaraButton != null) _selectSolaraButton.onClick.RemoveListener(HandleSelectSolaraClicked);
            if (_selectUmbralButton != null) _selectUmbralButton.onClick.RemoveListener(HandleSelectUmbralClicked);
            if (_selectSylvanButton != null) _selectSylvanButton.onClick.RemoveListener(HandleSelectSylvanClicked);
            if (_selectPyroclastButton != null) _selectPyroclastButton.onClick.RemoveListener(HandleSelectPyroclastClicked);
            if (_selectAstralButton != null) _selectAstralButton.onClick.RemoveListener(HandleSelectAstralClicked);
            if (_cycleAiFactionButton != null) _cycleAiFactionButton.onClick.RemoveListener(CycleAiFaction);
            if (_deckStartMatchButton != null) _deckStartMatchButton.onClick.RemoveListener(HandlePlayVsAiClicked);
            if (_deckBackButton != null) _deckBackButton.onClick.RemoveListener(ShowMainMenu);

            if (_openOnePackButton != null) _openOnePackButton.onClick.RemoveListener(HandleOpenOnePackClicked);
            if (_buyTenPacksMockButton != null) _buyTenPacksMockButton.onClick.RemoveListener(BuyTenPacksMock);
            if (_toggleOddsButton != null) _toggleOddsButton.onClick.RemoveListener(HandleToggleOddsClicked);
            if (_packBackButton != null) _packBackButton.onClick.RemoveListener(ShowMainMenu);

            if (_settingsBackButton != null) _settingsBackButton.onClick.RemoveListener(ShowMainMenu);
            if (_confirmMulliganButton != null) _confirmMulliganButton.onClick.RemoveListener(ConfirmMulligan);
            if (_rematchButton != null) _rematchButton.onClick.RemoveListener(HandlePlayVsAiClicked);
            if (_resultMainMenuButton != null) _resultMainMenuButton.onClick.RemoveListener(ShowMainMenu);
        }
    }
}
