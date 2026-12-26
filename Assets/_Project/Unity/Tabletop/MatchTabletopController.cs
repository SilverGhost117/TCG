using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Competitive;
using Aethercrown.Core.Import;
using Aethercrown.Core.Rules;
using Aethercrown.Core.Simulation;
using Aethercrown.Unity.Audio;
using Aethercrown.Unity.Cards;
using Aethercrown.Unity.Import;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aethercrown.Unity.Tabletop
{
    /// <summary>
    /// Root tabletop controller for Match.unity implementing Docs/CARD_FRAME_AND_HUD_SPEC.md (§3).
    /// Strictly enforces STUDIO_RULES.md: NEVER mutates GameState directly; submits immutable
    /// <see cref="PlayerAction"/> commands to <see cref="TurnPhaseMachine"/> and plays back the
    /// resulting <see cref="GameEvent"/> stream to drive Unity UI, VFX juice, Battle Log, and AudioManager.
    /// </summary>
    public sealed class MatchTabletopController : MonoBehaviour
    {
        private enum InteractionMode
        {
            Default = 0,
            SelectPlayTarget = 1,
            SelectEvolveUnit = 2,
            SelectAttackTarget = 3
        }

        private const float HandCardScale = 0.85f;
        private const float HandCardHoverScale = 1.06f;
        private const float HandCardHoverRaisePixels = 48f;
        private const float HpCountdownStepInterval = 0.075f;

        private static readonly Color EvolveReadyBaseColor = new Color(0.84f, 0.62f, 0.14f, 1.00f);
        private static readonly Color EvolveReadyPulseColor = new Color(1.00f, 0.90f, 0.42f, 1.00f);
        private static readonly Color EvolveActiveModeColor = new Color(1.00f, 0.86f, 0.30f, 1.00f);
        private static readonly Color EvolveDisabledColor = new Color(0.24f, 0.24f, 0.30f, 0.88f);

        [Header("Data & Prefab References")]
        [SerializeField] private CardDatabaseAsset _cardDatabaseAsset = null;
        [SerializeField] private CardVisualController _cardViewPrefab = null;
        [SerializeField] private ulong _defaultMatchSeed = 20261224UL;
        [SerializeField] private bool _autoStartDefaultMatchOnStart = false;
        [SerializeField] private bool _autoResolveOpeningMulligan = false;
        [SerializeField] private float _eventPlaybackIntervalSeconds = 0.08f;
        [SerializeField] private float _aiActionDelaySeconds = 0.45f;
        [SerializeField] private bool _reducedMotion = false;

        [Header("Polish & Companion Controllers")]
        [SerializeField] private MatchVfxJuiceController _vfxJuiceController = null;
        [SerializeField] private AudioManager _audioManager = null;
        [SerializeField] private CardInspectorView _cardInspectorView = null;
        [SerializeField] private BattleLogPanelView _battleLogPanel = null;

        [Header("Board Slots (5 per Player)")]
        [SerializeField] private TabletopSlotView[] _player0BoardSlots = new TabletopSlotView[PlayerState.BoardCapacity];
        [SerializeField] private TabletopSlotView[] _player1BoardSlots = new TabletopSlotView[PlayerState.BoardCapacity];

        [Header("Hand & Leader Anchors")]
        [SerializeField] private RectTransform _activePlayerHandContainer = null;
        [SerializeField] private RectTransform _player0LeaderAnchor = null;
        [SerializeField] private RectTransform _player1LeaderAnchor = null;
        [SerializeField] private RectTransform _player0DeckAnchor = null;
        [SerializeField] private GameObject[] _enemyHandCardBacks = new GameObject[PlayerState.MaxHandSize];

        [Header("Spec §3 Persistent HUD Clusters (Both Players)")]
        [SerializeField] private ManaGemClusterView _player0ManaCluster = null;
        [SerializeField] private ManaGemClusterView _player1ManaCluster = null;
        [SerializeField] private EpOrbClusterView _player0EpCluster = null;
        [SerializeField] private EpOrbClusterView _player1EpCluster = null;
        [SerializeField] private ResourceRailClusterView _player0ResourceRail = null;
        [SerializeField] private ResourceRailClusterView _player1ResourceRail = null;
        [SerializeField] private Text _player0HpText = null;
        [SerializeField] private Text _player1HpText = null;
        [SerializeField] private Image _player0HpAlertEdge = null;
        [SerializeField] private Image _player1HpAlertEdge = null;
        [SerializeField] private Text _enemyHandCountText = null;

        [Header("HUD Labels")]
        [SerializeField] private Text _turnBannerText = null;
        [SerializeField] private Text _player0StatsText = null;
        [SerializeField] private Text _player1StatsText = null;
        [SerializeField] private Text _statusHintText = null;
        [SerializeField] private Text _eventLogText = null;
        [SerializeField] private Text _epOrbStatusText = null;

        [Header("Action Buttons, EP Orb & Mute Toggle")]
        [SerializeField] private Button _endTurnButton = null;
        [SerializeField] private Text _endTurnButtonLabel = null;
        [SerializeField] private Button _evolveModeButton = null;
        [SerializeField] private Image _evolveButtonImage = null;
        [SerializeField] private Text _evolveButtonLabel = null;
        [SerializeField] private Button _epOrbButton = null;
        [SerializeField] private Button _attackEnemyLeaderButton = null;
        [SerializeField] private Button _concedeButton = null;
        [SerializeField] private Button _muteToggleButton = null;
        [SerializeField] private Text _muteToggleLabel = null;

        [Header("On-Demand Graveyard Inspect Overlay")]
        [SerializeField] private GameObject _graveyardOverlayPanel = null;
        [SerializeField] private Text _graveyardTitleText = null;
        [SerializeField] private Text _graveyardListText = null;
        [SerializeField] private Button _graveyardCloseButton = null;

        [Header("Optional Soulcraft Pay/Hold Modal Prompt")]
        [SerializeField] private bool _promptHumanForSoulcraft = true;
        [SerializeField] private GameObject _soulcraftPromptPanel = null;
        [SerializeField] private Text _soulcraftPromptText = null;
        [SerializeField] private Button _soulcraftSpendButton = null;
        [SerializeField] private Button _soulcraftSkipButton = null;

        private readonly TurnPhaseMachine _turnPhaseMachine = new TurnPhaseMachine();
        private readonly PracticeAiAgent _aiAgent = new PracticeAiAgent();
        private readonly Queue<GameEvent> _eventPlaybackQueue = new Queue<GameEvent>();
        private readonly List<string> _recentEventLogLines = new List<string>(16);
        private readonly List<CardVisualController> _spawnedHandViews = new List<CardVisualController>(PlayerState.MaxHandSize);
        private readonly List<int> _mulliganReplacementIds = new List<int>(3);

        private CardDatabase _cardDatabase;
        private GameState _gameState;
        private InteractionMode _interactionMode = InteractionMode.Default;
        private int _selectedSourceInstanceId = PlayerAction.NoTarget;
        private PlayerAction _pendingSoulcraftAction;
        private int _pendingSoulcraftCost;
        private bool _aiOpponentEnabled = true;
        private int _localPlayerSlot = 0;
        private float _playbackTimer;
        private float _aiThinkTimer;
        private ulong _matchCounter;
        private bool _matchEndedNotified;

        // Animated Hero HP badge state
        private int _displayedP0Hp = PlayerState.StartingLeaderHealth;
        private int _targetP0Hp = PlayerState.StartingLeaderHealth;
        private int _displayedP1Hp = PlayerState.StartingLeaderHealth;
        private int _targetP1Hp = PlayerState.StartingLeaderHealth;
        private float _hpAnimTimer;
        private bool _isEvolveLegalNow;

        /// <summary>Gets the read-only current GameState snapshot.</summary>
        public GameState CurrentGameState => _gameState;

        /// <summary>Gets the loaded read-only CardDatabase.</summary>
        public CardDatabase CardDatabase => _cardDatabase;

        /// <summary>Gets the currently selected Mulligan replacement instance IDs (0..3).</summary>
        public IReadOnlyList<int> SelectedMulliganIds => _mulliganReplacementIds;

        /// <summary>Gets whether the Pay/Hold Soulcraft modal is awaiting a human decision.</summary>
        public bool HasPendingSoulcraftPrompt => _pendingSoulcraftAction != null;

        /// <summary>Gets the Soul cost of the currently pending Soulcraft prompt (0 when idle).</summary>
        public int PendingSoulcraftCost => _pendingSoulcraftCost;

        /// <summary>Gets whether reduced-motion mode is enabled (disables aura pulse &amp; alert pulse).</summary>
        public bool ReducedMotion => _reducedMotion;

        /// <summary>Gets whether the player is currently in Evolve unit-selection targeting mode.</summary>
        public bool IsSelectingEvolveTarget => _interactionMode == InteractionMode.SelectEvolveUnit;

        /// <summary>Gets whether manual Evolution is currently legal (unlocked, EP &gt; 0, unused, valid target on board).</summary>
        public bool IsEvolveCurrentlyLegal => _isEvolveLegalNow;

        /// <summary>Gets the current HP integer displayed on Player 0's hero badge.</summary>
        public int DisplayedPlayer0Hp => _displayedP0Hp;

        /// <summary>Gets the current HP integer displayed on Player 1's hero badge.</summary>
        public int DisplayedPlayer1Hp => _displayedP1Hp;

        /// <summary>Raised when a match concludes and its MatchEndedEvent finishes playback.</summary>
        public event Action<MatchResult, string> OnMatchEnded;

        /// <summary>Raised when Mulligan completes and Turn 1 Main Phase begins.</summary>
        public event Action OnMulliganCompleted;

        private void Awake()
        {
            EnsureHudBindings();
            WireButtons();
            WireSlots(_player0BoardSlots, 0);
            WireSlots(_player1BoardSlots, 1);

            if (_player0ResourceRail != null)
            {
                _player0ResourceRail.Initialize(0, OpenGraveyardInspect);
            }

            if (_player1ResourceRail != null)
            {
                _player1ResourceRail.Initialize(1, OpenGraveyardInspect);
            }

            AudioManager audio = ResolveAudioManager();
            if (audio != null)
            {
                audio.OnMuteStateChanged += HandleMuteStateChanged;
                RefreshMuteToggleLabel(audio.IsMuted);
            }
        }

        private void Start()
        {
            EnsureCardDatabaseLoaded();
            if (_autoStartDefaultMatchOnStart)
            {
                InitializeDefaultMatch();
            }
        }

        private void OnDestroy()
        {
            UnwireButtons();

            AudioManager audio = ResolveAudioManager();
            if (audio != null)
            {
                audio.OnMuteStateChanged -= HandleMuteStateChanged;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            UpdateLowHealthAlertPulse();
            UpdateEvolveButtonPulse();
            UpdateAnimatedHeroHp(dt);

            // Keyboard shortcuts for Pay / Hold Soulcraft modal (Enter/Y/1 -> Pay, Esc/N/2 -> Hold)
            if (HasPendingSoulcraftPrompt)
            {
                PollSoulcraftKeyboardShortcuts();
                return;
            }

            // Cancel Evolve / Attack / Play targeting on Right-Click or Escape
            if (_interactionMode != InteractionMode.Default &&
                (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Escape)))
            {
                HandleCancelTargetingInput();
                return;
            }

            if (_vfxJuiceController != null && _vfxJuiceController.IsInHitstop)
            {
                return;
            }

            if (_eventPlaybackQueue.Count > 0)
            {
                _playbackTimer -= dt;
                if (_playbackTimer > 0f)
                {
                    return;
                }

                GameEvent nextEvent = _eventPlaybackQueue.Dequeue();
                HandleEventPlayback(nextEvent);
                _playbackTimer = _eventPlaybackIntervalSeconds > 0.005f ? _eventPlaybackIntervalSeconds : 0.08f;

                if (_eventPlaybackQueue.Count == 0)
                {
                    RefreshTabletopVisuals();
                }

                return;
            }

            // Automated Practice vs. AI opponent turn execution strictly through PlayerAction -> TurnPhaseMachine.
            if (_aiOpponentEnabled &&
                _gameState != null &&
                _gameState.MatchResult == MatchResult.Ongoing &&
                _gameState.CurrentPhase == TurnPhase.Main &&
                _gameState.ActivePlayerIndex != _localPlayerSlot)
            {
                _aiThinkTimer -= dt;
                if (_aiThinkTimer <= 0f)
                {
                    int aiSlot = _gameState.ActivePlayerIndex;
                    PlayerAction aiAction = _aiAgent.DecideNextAction(_gameState, aiSlot);
                    if (!SubmitPlayerAction(aiAction))
                    {
                        SubmitPlayerAction(PlayerAction.EndTurn(aiSlot));
                    }

                    _aiThinkTimer = _aiActionDelaySeconds > 0.05f ? _aiActionDelaySeconds : 0.45f;
                }
            }
        }

        /// <summary>Cancels active Evolve, Attack, or Play targeting mode cleanly (called on Right-Click or Escape).</summary>
        public bool HandleCancelTargetingInput()
        {
            if (_interactionMode == InteractionMode.Default)
            {
                return false;
            }

            ClearSelection();
            SetStatusHint(string.Empty);
            RefreshTabletopVisuals();
            return true;
        }

        /// <summary>Advances the animated Hero HP badge countdown by <paramref name="deltaTime"/> seconds.</summary>
        public void UpdateAnimatedHeroHp(float deltaTime)
        {
            if (_displayedP0Hp == _targetP0Hp && _displayedP1Hp == _targetP1Hp)
            {
                _hpAnimTimer = 0f;
                return;
            }

            _hpAnimTimer -= deltaTime;
            if (_hpAnimTimer > 0f)
            {
                return;
            }

            _hpAnimTimer = HpCountdownStepInterval;

            if (_displayedP0Hp != _targetP0Hp)
            {
                _displayedP0Hp += _displayedP0Hp > _targetP0Hp ? -1 : 1;
                WriteHeroHpBadgeText(0, _displayedP0Hp);
            }

            if (_displayedP1Hp != _targetP1Hp)
            {
                _displayedP1Hp += _displayedP1Hp > _targetP1Hp ? -1 : 1;
                WriteHeroHpBadgeText(1, _displayedP1Hp);
            }
        }

        /// <summary>Enables or disables reduced-motion mode across board auras and HUD pulses.</summary>
        public void SetReducedMotion(bool enabled)
        {
            _reducedMotion = enabled;
            RefreshTabletopVisuals();
        }

        /// <summary>
        /// Ensures the read-only <see cref="CardDatabase"/> is loaded from Inspector asset or Docs/CARD_DATABASE.csv.
        /// </summary>
        public CardDatabase EnsureCardDatabaseLoaded()
        {
            if (_cardDatabase == null || _cardDatabase.Count == 0)
            {
                _cardDatabase = LoadCardDatabase();
            }

            return _cardDatabase;
        }

        /// <summary>
        /// Loads the card database and boots a starter Solara vs. Umbral match.
        /// </summary>
        public void InitializeDefaultMatch()
        {
            StartMatchVsAi(Faction.Solara, Faction.Umbral, _defaultMatchSeed);
        }

        /// <summary>
        /// Initializes a 1v1 Practice vs. AI match using validated 40-card starter decks for both factions.
        /// </summary>
        public bool StartMatchVsAi(Faction playerFaction, Faction aiFaction, ulong matchSeed = 0UL)
        {
            EnsureHudBindings();
            EnsureCardDatabaseLoaded();
            if (_cardDatabase == null || _cardDatabase.Count == 0)
            {
                SetStatusHint("Unable to load CardDatabase. Ensure Docs/CARD_DATABASE.csv or CardDatabaseAsset is configured.");
                return false;
            }

            _matchCounter++;
            ulong resolvedSeed = matchSeed != 0UL ? matchSeed : (_defaultMatchSeed + _matchCounter * 7919UL);

            IReadOnlyList<string> playerDeck = PracticeAiAgent.BuildStarterDeck(_cardDatabase, playerFaction);
            IReadOnlyList<string> aiDeck = PracticeAiAgent.BuildStarterDeck(_cardDatabase, aiFaction);

            _eventPlaybackQueue.Clear();
            _recentEventLogLines.Clear();
            _mulliganReplacementIds.Clear();
            _matchEndedNotified = false;
            _aiOpponentEnabled = true;
            _localPlayerSlot = 0;
            _aiThinkTimer = _aiActionDelaySeconds > 0.05f ? _aiActionDelaySeconds : 0.45f;
            CloseGraveyardInspect();
            ClearSelection();

            if (_battleLogPanel != null)
            {
                _battleLogPanel.Clear();
            }

            if (_player0EpCluster != null)
            {
                _player0EpCluster.ResetMatchState();
            }

            if (_player1EpCluster != null)
            {
                _player1EpCluster.ResetMatchState();
            }

            _gameState = _turnPhaseMachine.CreateMatch(
                _cardDatabase,
                playerFaction,
                playerDeck,
                aiFaction,
                aiDeck,
                resolvedSeed,
                out List<GameEvent> setupEvents);

            SyncHeroHpBadgesImmediate();
            EnqueueEvents(setupEvents);

            AudioManager audio = ResolveAudioManager();
            if (audio != null)
            {
                audio.PlayMatchBgm();
                RefreshMuteToggleLabel(audio.IsMuted);
            }

            if (_autoResolveOpeningMulligan && _gameState.CurrentPhase == TurnPhase.Mulligan)
            {
                ConfirmHumanMulligan();
            }

            RefreshTabletopVisuals();
            return true;
        }

        /// <summary>Gets the human player's current opening hand during Mulligan.</summary>
        public IReadOnlyList<CardInstance> GetHumanOpeningHand()
        {
            if (_gameState == null)
            {
                return Array.Empty<CardInstance>();
            }

            return _gameState.GetPlayer(_localPlayerSlot).Hand;
        }

        /// <summary>Toggles whether an opening-hand card is marked for replacement during Mulligan (0..3).</summary>
        public bool ToggleMulliganSelection(int cardInstanceId)
        {
            if (_gameState == null || _gameState.CurrentPhase != TurnPhase.Mulligan)
            {
                return false;
            }

            int idx = _mulliganReplacementIds.IndexOf(cardInstanceId);
            if (idx >= 0)
            {
                _mulliganReplacementIds.RemoveAt(idx);
                return false;
            }

            if (_mulliganReplacementIds.Count < 3)
            {
                _mulliganReplacementIds.Add(cardInstanceId);
                return true;
            }

            return false;
        }

        /// <summary>Returns true if <paramref name="cardInstanceId"/> is queued for Mulligan replacement.</summary>
        public bool IsSelectedForMulligan(int cardInstanceId)
        {
            return _mulliganReplacementIds.Contains(cardInstanceId);
        }

        /// <summary>
        /// Submits the human player's Mulligan choice (0..3 replacements) and resolves the AI's Mulligan
        /// through <see cref="TurnPhaseMachine"/>.
        /// </summary>
        public bool ConfirmHumanMulligan()
        {
            if (_gameState == null || _gameState.CurrentPhase != TurnPhase.Mulligan)
            {
                return false;
            }

            int[] humanReplacements = _mulliganReplacementIds.ToArray();
            _mulliganReplacementIds.Clear();

            bool ok = SubmitPlayerAction(PlayerAction.SubmitMulligan(_localPlayerSlot, humanReplacements));
            if (!ok)
            {
                return false;
            }

            int aiSlot = 1 - _localPlayerSlot;
            if (_gameState.CurrentPhase == TurnPhase.Mulligan)
            {
                PlayerAction aiMulligan = _aiAgent.DecideNextAction(_gameState, aiSlot);
                SubmitPlayerAction(aiMulligan);
            }

            SyncHeroHpBadgesImmediate();
            OnMulliganCompleted?.Invoke();
            RefreshTabletopVisuals();
            return true;
        }

        /// <summary>
        /// Single entry point for all match state transitions from Unity UI.
        /// Validates and executes <paramref name="action"/> through <see cref="TurnPhaseMachine"/> and queues emitted events.
        /// </summary>
        public bool SubmitPlayerAction(PlayerAction action)
        {
            if (_gameState == null || action == null)
            {
                return false;
            }

            if (!_turnPhaseMachine.TryExecuteAction(_gameState, action, out ActionValidationResult validation, out List<GameEvent> events))
            {
                SetStatusHint("Illegal Action: " + validation.Reason);
                return false;
            }

            ClearSelection();
            EnqueueEvents(events);
            SetStatusHint(string.Empty);

            // Always refresh Mana, EP, Resources, Hero HP badges, Board, and Hand immediately on every state change!
            RefreshTabletopVisuals();
            return true;
        }

        /// <summary>
        /// Forces immediate HUD synchronization (Mana clusters, Hero HP badges, EP orbs, Resource rails)
        /// from the read-only <see cref="GameState"/>.
        /// </summary>
        public void ForceRefreshHudFromState()
        {
            if (_gameState == null)
            {
                return;
            }

            SyncHeroHpBadgesImmediate();
            RefreshTabletopVisuals();
        }

        /// <summary>Updates the read-only Card Inspector panel for hover/focus preview.</summary>
        public void InspectCard(CardData card, bool isEvolved)
        {
            if (_cardInspectorView != null)
            {
                _cardInspectorView.ShowCard(card, isEvolved);
            }
        }

        /// <summary>Opens the on-demand read-only Graveyard inspection overlay for the specified player seat (0 or 1).</summary>
        public void OpenGraveyardInspect(int playerId)
        {
            if (_gameState == null || _graveyardOverlayPanel == null)
            {
                return;
            }

            PlayUiClick();
            PlayerState player = _gameState.GetPlayer(playerId);
            _graveyardOverlayPanel.SetActive(true);

            if (_graveyardTitleText != null)
            {
                string ownerName = playerId == _localPlayerSlot ? "YOUR GRAVEYARD" : "ENEMY GRAVEYARD";
                _graveyardTitleText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} ({1} cards · {2} Souls)",
                    ownerName,
                    player.Graveyard.Count,
                    player.SoulCount);
            }

            if (_graveyardListText != null)
            {
                if (player.Graveyard.Count == 0)
                {
                    _graveyardListText.text = "No cards in Graveyard yet.";
                }
                else
                {
                    var sb = new StringBuilder();
                    for (int i = player.Graveyard.Count - 1; i >= 0; i--)
                    {
                        CardInstance card = player.Graveyard[i];
                        if (sb.Length > 0)
                        {
                            sb.Append('\n');
                        }

                        sb.Append(card.Definition.ManaCost.ToString(CultureInfo.InvariantCulture));
                        sb.Append(" Mana — ");
                        sb.Append(card.Definition.CardName);
                        sb.Append(" (");
                        sb.Append(card.Definition.CardType);
                        sb.Append(')');
                    }

                    _graveyardListText.text = sb.ToString();
                }
            }
        }

        /// <summary>Closes the on-demand Graveyard inspection overlay.</summary>
        public void CloseGraveyardInspect()
        {
            if (_graveyardOverlayPanel != null)
            {
                _graveyardOverlayPanel.SetActive(false);
            }
        }

        /// <summary>
        /// Returns true if the player has at least one card in Hand with an optional SpendSoul(X) gate
        /// currently affordable with <see cref="PlayerState.SoulCount"/> (Spec §3 Soul pulse trigger).
        /// </summary>
        public static bool HasAffordableSpendSoulInHand(PlayerState player)
        {
            if (player == null || player.SoulCount <= 0)
            {
                return false;
            }

            for (int i = 0; i < player.Hand.Count; i++)
            {
                CardInstance card = player.Hand[i];
                if (card != null &&
                    EffectCommandExecutor.TryGetOptionalSpendSoulCost(card.Definition, TriggerType.OnPlay, false, out int cost) &&
                    player.SoulCount >= cost)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Returns true if the player has at least one non-evolved Unit on the board eligible for Evolution.
        /// </summary>
        public static bool HasEvolvableUnitOnBoard(PlayerState player)
        {
            if (player == null)
            {
                return false;
            }

            for (int i = 0; i < PlayerState.BoardCapacity; i++)
            {
                CardInstance unit = player.Board[i];
                if (unit != null && unit.Definition.CanEvolve && !unit.IsEvolved)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Returns true ONLY when manual Evolution is completely legal right now:
        /// EP unlocked, EP &gt; 0, manual evolve unused this turn, AND at least one valid target on board.
        /// </summary>
        public static bool CanPlayerEvolveWithTarget(PlayerState player)
        {
            return CanPlayerEvolve(player) && HasEvolvableUnitOnBoard(player);
        }

        /// <summary>
        /// Submits a human <see cref="PlayerAction"/>, pausing for the Pay/Hold Soulcraft modal
        /// when the card has an affordable <c>SpendSoul(X)</c> clause and the prompt UI is active
        /// (focusing Pay by default and enabling keyboard shortcuts);
        /// otherwise falls back seamlessly to auto-confirm (<c>spendSoulChoice: true</c>).
        /// </summary>
        public bool SubmitHumanActionWithOptionalSoulcraft(PlayerAction action)
        {
            if (_gameState == null || action == null)
            {
                return false;
            }

            if (_promptHumanForSoulcraft && _soulcraftPromptPanel != null && TryInspectAffordableSoulcraft(action, out CardData cardDef, out int soulCost, out int currentSouls))
            {
                _pendingSoulcraftAction = action;
                _pendingSoulcraftCost = soulCost;
                _soulcraftPromptPanel.SetActive(true);
                if (_soulcraftPromptText != null)
                {
                    _soulcraftPromptText.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "SOULCRAFT {0} — {1}\nPay {0} Souls (You have {2}) to activate bonus effect, or Hold Souls?\n[Enter / Y / 1: Pay]   [Esc / N / 2: Hold]",
                        soulCost,
                        cardDef.CardName,
                        currentSouls);
                }

                if (_soulcraftSpendButton != null && EventSystem.current != null)
                {
                    EventSystem.current.SetSelectedGameObject(_soulcraftSpendButton.gameObject);
                }

                SetStatusHint("Soulcraft ready: Pay (Enter/Y/1) or Hold (Esc/N/2) for " + cardDef.CardName + ".");
                return true;
            }

            return SubmitPlayerAction(action);
        }

        /// <summary>
        /// Processes a keyboard shortcut for the active Pay/Hold Soulcraft modal.
        /// Enter / KeypadEnter / Y / Alpha1 -&gt; Pay (SpendSoulChoice = true);
        /// Escape / N / Alpha2 -&gt; Hold (SpendSoulChoice = false).
        /// </summary>
        public bool HandleSoulcraftShortcutKey(KeyCode key)
        {
            if (!HasPendingSoulcraftPrompt)
            {
                return false;
            }

            switch (key)
            {
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                case KeyCode.Y:
                case KeyCode.Alpha1:
                    return ResolvePendingSoulcraftPrompt(true);

                case KeyCode.Escape:
                case KeyCode.N:
                case KeyCode.Alpha2:
                    return ResolvePendingSoulcraftPrompt(false);

                default:
                    return false;
            }
        }

        /// <summary>
        /// Completes the pending Soulcraft modal prompt with either <c>true</c> (Pay Souls) or <c>false</c> (Hold Souls),
        /// forwarding the decision strictly through <see cref="PlayerAction.SpendSoulChoice"/>.
        /// </summary>
        public bool ResolvePendingSoulcraftPrompt(bool spendSouls)
        {
            if (_pendingSoulcraftAction == null)
            {
                return false;
            }

            PlayUiClick();
            PlayerAction pending = _pendingSoulcraftAction;
            ClearPendingSoulcraftPrompt();

            PlayerAction resolved;
            if (pending.ActionType == PlayerActionType.PlayCard)
            {
                resolved = PlayerAction.PlayCard(
                    pending.PlayerId,
                    pending.SourceInstanceId,
                    pending.PrimaryTargetInstanceId,
                    pending.SecondaryTargetInstanceId,
                    pending.DiscardCardInstanceId,
                    spendSouls);
            }
            else if (pending.ActionType == PlayerActionType.EvolveUnit)
            {
                resolved = PlayerAction.EvolveUnit(
                    pending.PlayerId,
                    pending.SourceInstanceId,
                    pending.PrimaryTargetInstanceId,
                    pending.SecondaryTargetInstanceId,
                    spendSouls);
            }
            else
            {
                resolved = pending;
            }

            return SubmitPlayerAction(resolved);
        }

        /// <summary>
        /// Enters or exits Evolve targeting mode when the Evolve button / EP orb is clicked.
        /// Public so UI tests can exercise the full Evolve flow directly.
        /// </summary>
        public void TriggerEvolveModeButton()
        {
            HandleEvolveModeClicked();
        }

        /// <summary>Processes a single queued <see cref="GameEvent"/> for playback (public for deterministic testing).</summary>
        public void ProcessSingleEventForPlayback(GameEvent evt)
        {
            HandleEventPlayback(evt);
        }

        private void PollSoulcraftKeyboardShortcuts()
        {
            if (Input.GetKeyDown(KeyCode.Return))
            {
                HandleSoulcraftShortcutKey(KeyCode.Return);
            }
            else if (Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                HandleSoulcraftShortcutKey(KeyCode.KeypadEnter);
            }
            else if (Input.GetKeyDown(KeyCode.Y))
            {
                HandleSoulcraftShortcutKey(KeyCode.Y);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha1))
            {
                HandleSoulcraftShortcutKey(KeyCode.Alpha1);
            }
            else if (Input.GetKeyDown(KeyCode.Escape))
            {
                HandleSoulcraftShortcutKey(KeyCode.Escape);
            }
            else if (Input.GetKeyDown(KeyCode.N))
            {
                HandleSoulcraftShortcutKey(KeyCode.N);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha2))
            {
                HandleSoulcraftShortcutKey(KeyCode.Alpha2);
            }
        }

        private bool TryInspectAffordableSoulcraft(PlayerAction action, out CardData cardDef, out int soulCost, out int currentSouls)
        {
            cardDef = null;
            soulCost = 0;
            currentSouls = 0;

            if (_gameState == null || action == null)
            {
                return false;
            }

            PlayerState player = _gameState.GetPlayer(action.PlayerId);
            currentSouls = player.SoulCount;

            if (action.ActionType == PlayerActionType.PlayCard)
            {
                CardInstance handCard = FindHandCard(player, action.SourceInstanceId);
                if (handCard == null)
                {
                    return false;
                }

                cardDef = handCard.Definition;
                return EffectCommandExecutor.TryGetOptionalSpendSoulCost(cardDef, TriggerType.OnPlay, false, out soulCost)
                    && currentSouls >= soulCost;
            }

            if (action.ActionType == PlayerActionType.EvolveUnit)
            {
                CardInstance unit = player.FindCardOnBoard(action.SourceInstanceId);
                if (unit == null)
                {
                    return false;
                }

                cardDef = unit.Definition;
                return EffectCommandExecutor.TryGetOptionalSpendSoulCost(cardDef, TriggerType.OnEvolve, true, out soulCost)
                    && currentSouls >= soulCost;
            }

            return false;
        }

        private void ClearPendingSoulcraftPrompt()
        {
            _pendingSoulcraftAction = null;
            _pendingSoulcraftCost = 0;
            if (_soulcraftPromptPanel != null)
            {
                _soulcraftPromptPanel.SetActive(false);
            }
        }

        private void HandleSoulcraftSpendClicked() => ResolvePendingSoulcraftPrompt(true);

        private void HandleSoulcraftSkipClicked() => ResolvePendingSoulcraftPrompt(false);

        private void HandleMuteToggleClicked()
        {
            AudioManager audio = ResolveAudioManager();
            if (audio == null)
            {
                return;
            }

            bool nowMuted = audio.ToggleMute();
            RefreshMuteToggleLabel(nowMuted);
            if (!nowMuted)
            {
                audio.PlayButtonClick();
            }
        }

        private void HandleMuteStateChanged(bool muted)
        {
            RefreshMuteToggleLabel(muted);
        }

        private void RefreshMuteToggleLabel(bool muted)
        {
            if (_muteToggleLabel != null)
            {
                _muteToggleLabel.text = muted ? "MUTED" : "AUDIO: ON";
            }
        }

        private void HandleHandCardClicked(int cardInstanceId)
        {
            if (!CanHumanActInMainPhase() || HasPendingSoulcraftPrompt)
            {
                return;
            }

            int activePlayerId = _gameState.ActivePlayerIndex;
            PlayerAction directPlay = PlayerAction.PlayCard(activePlayerId, cardInstanceId);
            if (_turnPhaseMachine.ValidateAction(_gameState, directPlay).IsValid)
            {
                SubmitHumanActionWithOptionalSoulcraft(directPlay);
                return;
            }

            PlayerState activePlayer = _gameState.GetPlayer(activePlayerId);
            CardInstance handCard = FindHandCard(activePlayer, cardInstanceId);
            if (handCard != null && activePlayer.Hand.Count > 1)
            {
                int discardCandidate = PickDefaultDiscardFodder(activePlayer, cardInstanceId);
                if (discardCandidate != PlayerAction.NoTarget)
                {
                    PlayerAction withDiscard = PlayerAction.PlayCard(activePlayerId, cardInstanceId, discardCandidate);
                    if (_turnPhaseMachine.ValidateAction(_gameState, withDiscard).IsValid)
                    {
                        SubmitHumanActionWithOptionalSoulcraft(withDiscard);
                        return;
                    }
                }
            }

            if (HasAnyValidBoardTargetForPlay(activePlayerId, cardInstanceId))
            {
                PlayUiClick();
                _interactionMode = InteractionMode.SelectPlayTarget;
                _selectedSourceInstanceId = cardInstanceId;
                SetStatusHint("Select a Unit on the battlefield for " + (handCard != null ? handCard.Definition.CardName : "this card") + " (Right-click or Esc to cancel).");
                RefreshTabletopVisuals();
                return;
            }

            ActionValidationResult validation = _turnPhaseMachine.ValidateAction(_gameState, directPlay);
            SetStatusHint(validation.Reason);
        }

        private void HandleBoardSlotClicked(int ownerPlayerId, int slotIndex, int occupantInstanceId)
        {
            if (!CanHumanActInMainPhase() || HasPendingSoulcraftPrompt)
            {
                return;
            }

            int activeId = _gameState.ActivePlayerIndex;

            if (_interactionMode == InteractionMode.SelectPlayTarget)
            {
                if (occupantInstanceId != PlayerAction.NoTarget)
                {
                    PlayerAction targetedPlay = PlayerAction.PlayCard(activeId, _selectedSourceInstanceId, occupantInstanceId);
                    if (_turnPhaseMachine.ValidateAction(_gameState, targetedPlay).IsValid)
                    {
                        SubmitHumanActionWithOptionalSoulcraft(targetedPlay);
                        return;
                    }

                    PlayerState activePlayer = _gameState.GetPlayer(activeId);
                    int discardFodder = PickDefaultDiscardFodder(activePlayer, _selectedSourceInstanceId);
                    if (discardFodder != PlayerAction.NoTarget)
                    {
                        PlayerAction dualTargeted = PlayerAction.PlayCard(activeId, _selectedSourceInstanceId, discardFodder, occupantInstanceId);
                        if (_turnPhaseMachine.ValidateAction(_gameState, dualTargeted).IsValid)
                        {
                            SubmitHumanActionWithOptionalSoulcraft(dualTargeted);
                            return;
                        }
                    }
                }

                ClearSelection();
                RefreshTabletopVisuals();
                return;
            }

            if (_interactionMode == InteractionMode.SelectEvolveUnit)
            {
                if (ownerPlayerId == activeId && occupantInstanceId != PlayerAction.NoTarget)
                {
                    PlayerAction evoAction = PlayerAction.EvolveUnit(activeId, occupantInstanceId);
                    if (!_turnPhaseMachine.ValidateAction(_gameState, evoAction).IsValid)
                    {
                        int fallbackTarget = FindFirstBoardUnitInstanceId(_gameState.GetOpponent(activeId));
                        if (fallbackTarget != PlayerAction.NoTarget)
                        {
                            evoAction = PlayerAction.EvolveUnit(activeId, occupantInstanceId, fallbackTarget);
                        }
                    }

                    SubmitHumanActionWithOptionalSoulcraft(evoAction);
                }
                else
                {
                    ClearSelection();
                    RefreshTabletopVisuals();
                }

                return;
            }

            if (_interactionMode == InteractionMode.SelectAttackTarget)
            {
                if (ownerPlayerId != activeId && occupantInstanceId != PlayerAction.NoTarget)
                {
                    SubmitPlayerAction(PlayerAction.DeclareAttack(activeId, _selectedSourceInstanceId, occupantInstanceId));
                }
                else
                {
                    ClearSelection();
                    RefreshTabletopVisuals();
                }

                return;
            }

            // Default mode: clicking an active player's unit selects it as an attacker.
            if (ownerPlayerId == activeId && occupantInstanceId != PlayerAction.NoTarget)
            {
                PlayUiClick();
                _interactionMode = InteractionMode.SelectAttackTarget;
                _selectedSourceInstanceId = occupantInstanceId;
                SetStatusHint("Select an enemy Unit or Enemy Leader to attack (Right-click or Esc to cancel).");
                RefreshTabletopVisuals();
            }
        }

        private void HandleAttackEnemyLeaderClicked()
        {
            if (!CanHumanActInMainPhase() || HasPendingSoulcraftPrompt)
            {
                return;
            }

            if (_interactionMode == InteractionMode.SelectAttackTarget && _selectedSourceInstanceId != PlayerAction.NoTarget)
            {
                PlayUiClick();
                SubmitPlayerAction(PlayerAction.DeclareAttack(_gameState.ActivePlayerIndex, _selectedSourceInstanceId, PlayerAction.NoTarget));
            }
        }

        private void HandleEvolveModeClicked()
        {
            if (!CanHumanActInMainPhase() || HasPendingSoulcraftPrompt)
            {
                return;
            }

            PlayUiClick();
            if (_interactionMode == InteractionMode.SelectEvolveUnit)
            {
                ClearSelection();
                SetStatusHint(string.Empty);
            }
            else
            {
                PlayerState player = _gameState.GetPlayer(_gameState.ActivePlayerIndex);
                if (player.TurnNumber < player.EvoUnlockTurn)
                {
                    SetStatusHint(string.Format(CultureInfo.InvariantCulture, "Evolution locked until Turn {0}.", player.EvoUnlockTurn));
                    return;
                }

                if (player.CurrentEP <= 0)
                {
                    SetStatusHint("No Evolution Points (EP) remaining.");
                    return;
                }

                if (player.HasManuallyEvolvedThisTurn)
                {
                    SetStatusHint("You have already manually Evolved a unit this turn.");
                    return;
                }

                if (!HasEvolvableUnitOnBoard(player))
                {
                    SetStatusHint("Play a Unit onto the board first to Evolve it (1 EP).");
                    return;
                }

                _interactionMode = InteractionMode.SelectEvolveUnit;
                _selectedSourceInstanceId = PlayerAction.NoTarget;
                SetStatusHint("Select a unit to Evolve (1 EP) — Right-click or Esc to cancel.");
            }

            RefreshTabletopVisuals();
        }

        private void HandleEndTurnClicked()
        {
            if (!CanHumanActInMainPhase())
            {
                return;
            }

            PlayUiClick();
            ClearPendingSoulcraftPrompt();
            SubmitPlayerAction(PlayerAction.EndTurn(_gameState.ActivePlayerIndex));
        }

        private void HandleConcedeClicked()
        {
            if (_gameState == null || _gameState.MatchResult != MatchResult.Ongoing)
            {
                return;
            }

            PlayUiClick();
            ClearPendingSoulcraftPrompt();
            SubmitPlayerAction(PlayerAction.Concede(_localPlayerSlot));
        }

        private void HandleGraveyardCloseClicked()
        {
            PlayUiClick();
            CloseGraveyardInspect();
        }

        private bool CanHumanActInMainPhase()
        {
            if (_gameState == null || _gameState.MatchResult != MatchResult.Ongoing || _gameState.CurrentPhase != TurnPhase.Main)
            {
                return false;
            }

            return !_aiOpponentEnabled || _gameState.ActivePlayerIndex == _localPlayerSlot;
        }

        private void ClearSelection()
        {
            _interactionMode = InteractionMode.Default;
            _selectedSourceInstanceId = PlayerAction.NoTarget;
            ClearPendingSoulcraftPrompt();
        }

        private void EnqueueEvents(List<GameEvent> events)
        {
            if (events == null)
            {
                return;
            }

            for (int i = 0; i < events.Count; i++)
            {
                _eventPlaybackQueue.Enqueue(events[i]);
            }
        }

        private void HandleEventPlayback(GameEvent evt)
        {
            if (evt == null)
            {
                return;
            }

            // Free auto-Evolution (e.g., Ascension Rite) flashes "FREE" ribbon without touching EP orbs.
            if (evt is UnitEvolvedEvent evoEvt && !evoEvt.IsManual)
            {
                EpOrbClusterView ownerCluster = evoEvt.PlayerId == 0 ? _player0EpCluster : _player1EpCluster;
                if (ownerCluster != null)
                {
                    ownerCluster.TriggerFreeEvolveFlash();
                }
            }

            // Animate Hero HP badge smoothly when LeaderDamagedEvent or LeaderHealedEvent plays.
            if (evt is LeaderDamagedEvent ldEvt)
            {
                BeginAnimatedHeroHpUpdate(ldEvt.TargetPlayerId, ldEvt.NewLeaderHealth + ldEvt.Damage, ldEvt.NewLeaderHealth);
            }
            else if (evt is LeaderHealedEvent lhEvt)
            {
                BeginAnimatedHeroHpUpdate(lhEvt.TargetPlayerId, lhEvt.NewLeaderHealth - lhEvt.ActualHeal, lhEvt.NewLeaderHealth);
            }

            // 1. Drive VFX & Game-Feel Juice from read-only state & slot anchors.
            if (_vfxJuiceController != null)
            {
                ResolveEventAnchors(evt, out RectTransform sourceRect, out RectTransform targetRect);
                _vfxJuiceController.HandleGameEvent(evt, _gameState, sourceRect, targetRect);
            }

            // 2. Drive SFX / BGM / Stingers through AudioManager.
            AudioManager audio = ResolveAudioManager();
            if (audio != null)
            {
                audio.HandleGameEvent(evt, _gameState, _localPlayerSlot);
            }

            // 3. Append plain-English color-coded entry to Battle Log panel + compact fallback log.
            if (_battleLogPanel != null)
            {
                _battleLogPanel.AppendEvent(evt, _gameState, _localPlayerSlot);
            }

            string line = FormatEventForLog(evt);
            if (!string.IsNullOrEmpty(line))
            {
                _recentEventLogLines.Add(line);
                if (_recentEventLogLines.Count > 12)
                {
                    _recentEventLogLines.RemoveAt(0);
                }

                if (_eventLogText != null)
                {
                    var sb = new StringBuilder();
                    for (int i = 0; i < _recentEventLogLines.Count; i++)
                    {
                        if (i > 0)
                        {
                            sb.Append('\n');
                        }

                        sb.Append(_recentEventLogLines[i]);
                    }

                    _eventLogText.text = sb.ToString();
                }
            }

            // 4. Refresh HUD clusters on key events so Mana/EP/HP never lag behind.
            if (_gameState != null && (evt is TurnStartedEvent || evt is CardPlayedEvent || evt is LeaderDamagedEvent || evt is LeaderHealedEvent || evt is UnitEvolvedEvent))
            {
                RefreshSpecHudClusters(preserveHpCountdown: evt is LeaderDamagedEvent || evt is LeaderHealedEvent);
            }

            // 5. Notify flow controller once MatchEndedEvent plays out.
            if (evt is MatchEndedEvent ended && !_matchEndedNotified)
            {
                _matchEndedNotified = true;
                OnMatchEnded?.Invoke(ended.Result, ended.Reason);
            }
        }

        private void BeginAnimatedHeroHpUpdate(int playerId, int fromHp, int toHp)
        {
            if (playerId == 0)
            {
                if (_displayedP0Hp == toHp)
                {
                    _displayedP0Hp = fromHp;
                }

                _targetP0Hp = toHp;
                if (_reducedMotion)
                {
                    _displayedP0Hp = toHp;
                }

                WriteHeroHpBadgeText(0, _displayedP0Hp);
            }
            else
            {
                if (_displayedP1Hp == toHp)
                {
                    _displayedP1Hp = fromHp;
                }

                _targetP1Hp = toHp;
                if (_reducedMotion)
                {
                    _displayedP1Hp = toHp;
                }

                WriteHeroHpBadgeText(1, _displayedP1Hp);
            }

            _hpAnimTimer = HpCountdownStepInterval;
        }

        private void SyncHeroHpBadgesImmediate()
        {
            if (_gameState == null)
            {
                return;
            }

            _displayedP0Hp = _gameState.Player0.LeaderHealth;
            _targetP0Hp = _displayedP0Hp;
            _displayedP1Hp = _gameState.Player1.LeaderHealth;
            _targetP1Hp = _displayedP1Hp;
            WriteHeroHpBadgeText(0, _displayedP0Hp);
            WriteHeroHpBadgeText(1, _displayedP1Hp);
        }

        private void WriteHeroHpBadgeText(int playerId, int hpValue)
        {
            Text target = playerId == 0 ? _player0HpText : _player1HpText;
            if (target != null)
            {
                target.text = "♥ " + hpValue.ToString(CultureInfo.InvariantCulture);
            }
        }

        private void ResolveEventAnchors(GameEvent evt, out RectTransform sourceRect, out RectTransform targetRect)
        {
            sourceRect = null;
            targetRect = null;

            switch (evt)
            {
                case CardDrawnEvent drawn:
                    sourceRect = _player0DeckAnchor;
                    targetRect = drawn.PlayerId == _localPlayerSlot ? _activePlayerHandContainer : _player1LeaderAnchor;
                    break;

                case AttackDeclaredEvent atk:
                    sourceRect = FindSlotAnchorForInstance(atk.AttackerInstanceId);
                    targetRect = atk.TargetInstanceId != PlayerAction.NoTarget
                        ? FindSlotAnchorForInstance(atk.TargetInstanceId)
                        : (atk.TargetPlayerId == 0 ? _player0LeaderAnchor : _player1LeaderAnchor);
                    break;

                case UnitDamagedEvent dmg:
                    sourceRect = FindSlotAnchorForInstance(dmg.SourceInstanceId);
                    targetRect = FindSlotAnchorForInstance(dmg.TargetInstanceId);
                    break;

                case LeaderDamagedEvent ld:
                    sourceRect = FindSlotAnchorForInstance(ld.SourceInstanceId);
                    if (sourceRect == null)
                    {
                        sourceRect = ld.TargetPlayerId == 0 ? _player1LeaderAnchor : _player0LeaderAnchor;
                    }

                    targetRect = ld.TargetPlayerId == 0 ? _player0LeaderAnchor : _player1LeaderAnchor;
                    break;

                case LeaderHealedEvent lh:
                    targetRect = lh.TargetPlayerId == 0 ? _player0LeaderAnchor : _player1LeaderAnchor;
                    break;

                case UnitHealedEvent uh:
                    targetRect = FindSlotAnchorForInstance(uh.TargetInstanceId);
                    break;

                case BarrierBrokenEvent bb:
                    targetRect = FindSlotAnchorForInstance(bb.UnitInstanceId);
                    break;

                case UnitEvolvedEvent evo:
                    targetRect = FindSlotAnchorForInstance(evo.UnitInstanceId);
                    break;

                case CardDestroyedEvent dead:
                    targetRect = FindSlotAnchorForInstance(dead.CardInstanceId);
                    break;
            }
        }

        private RectTransform FindSlotAnchorForInstance(int instanceId)
        {
            if (instanceId == PlayerAction.NoTarget)
            {
                return null;
            }

            for (int i = 0; i < _player0BoardSlots.Length; i++)
            {
                if (_player0BoardSlots[i] != null && _player0BoardSlots[i].OccupantInstanceId == instanceId)
                {
                    return _player0BoardSlots[i].CardAnchorRect;
                }
            }

            for (int i = 0; i < _player1BoardSlots.Length; i++)
            {
                if (_player1BoardSlots[i] != null && _player1BoardSlots[i].OccupantInstanceId == instanceId)
                {
                    return _player1BoardSlots[i].CardAnchorRect;
                }
            }

            return null;
        }

        private void RefreshTabletopVisuals()
        {
            if (_gameState == null)
            {
                return;
            }

            EnsureHudBindings();
            RefreshHudLabels();
            RefreshSpecHudClusters(preserveHpCountdown: false);
            RefreshBoardSlots(_player0BoardSlots, _gameState.Player0);
            RefreshBoardSlots(_player1BoardSlots, _gameState.Player1);
            // Always show the human player's hand when playing vs. AI; fallback to active player in hotseat.
            PlayerState handOwner = _aiOpponentEnabled ? _gameState.GetPlayer(_localPlayerSlot) : _gameState.ActivePlayer;
            RefreshActivePlayerHand(handOwner);
        }

        private void RefreshSpecHudClusters(bool preserveHpCountdown)
        {
            PlayerState p0 = _gameState.Player0;
            PlayerState p1 = _gameState.Player1;

            if (_player0ManaCluster != null)
            {
                _player0ManaCluster.Refresh(p0);
            }

            if (_player1ManaCluster != null)
            {
                _player1ManaCluster.Refresh(p1);
            }

            bool p0SelectingEvolve = _interactionMode == InteractionMode.SelectEvolveUnit && _gameState.ActivePlayerIndex == 0;
            bool p1SelectingEvolve = _interactionMode == InteractionMode.SelectEvolveUnit && _gameState.ActivePlayerIndex == 1;

            if (_player0EpCluster != null)
            {
                _player0EpCluster.Refresh(p0, p0SelectingEvolve, _reducedMotion);
            }

            if (_player1EpCluster != null)
            {
                _player1EpCluster.Refresh(p1, p1SelectingEvolve, _reducedMotion);
            }

            if (_player0ResourceRail != null)
            {
                _player0ResourceRail.Refresh(p0, HasAffordableSpendSoulInHand(p0), _reducedMotion);
            }

            if (_player1ResourceRail != null)
            {
                _player1ResourceRail.Refresh(p1, HasAffordableSpendSoulInHand(p1), _reducedMotion);
            }

            // Always keep both hero HP badges synced with PlayerState (unless actively stepping a countdown).
            _targetP0Hp = p0.LeaderHealth;
            _targetP1Hp = p1.LeaderHealth;
            if (!preserveHpCountdown)
            {
                _displayedP0Hp = _targetP0Hp;
                _displayedP1Hp = _targetP1Hp;
            }

            WriteHeroHpBadgeText(0, _displayedP0Hp);
            WriteHeroHpBadgeText(1, _displayedP1Hp);

            if (_player0HpAlertEdge != null)
            {
                _player0HpAlertEdge.gameObject.SetActive(p0.LeaderHealth <= 5);
            }

            if (_player1HpAlertEdge != null)
            {
                _player1HpAlertEdge.gameObject.SetActive(p1.LeaderHealth <= 5);
            }

            PlayerState enemy = _gameState.GetOpponent(_localPlayerSlot);
            if (_enemyHandCountText != null)
            {
                _enemyHandCountText.text = "Enemy Hand: " + enemy.Hand.Count.ToString(CultureInfo.InvariantCulture);
            }

            if (_enemyHandCardBacks != null)
            {
                for (int i = 0; i < _enemyHandCardBacks.Length; i++)
                {
                    if (_enemyHandCardBacks[i] != null)
                    {
                        _enemyHandCardBacks[i].SetActive(i < enemy.Hand.Count);
                    }
                }
            }

            bool canHumanAct = CanHumanActInMainPhase();
            if (_endTurnButton != null)
            {
                _endTurnButton.interactable = canHumanAct;
            }

            if (_endTurnButtonLabel != null)
            {
                _endTurnButtonLabel.text = canHumanAct ? "End Turn" : "Enemy Turn";
            }

            // Fix 6: Evolve Clarity — glow/pulse ONLY when fully legal (unlocked, EP > 0, unused, valid target on board).
            PlayerState local = _gameState.GetPlayer(_localPlayerSlot);
            _isEvolveLegalNow = canHumanAct && CanPlayerEvolveWithTarget(local);
            RefreshEvolveButtonVisuals(local, canHumanAct);
        }

        private void RefreshEvolveButtonVisuals(PlayerState local, bool canHumanAct)
        {
            bool selecting = _interactionMode == InteractionMode.SelectEvolveUnit;
            string label;

            if (selecting)
            {
                label = "SELECT UNIT...";
            }
            else if (local.TurnNumber < local.EvoUnlockTurn)
            {
                label = "LOCKED (T" + local.EvoUnlockTurn.ToString(CultureInfo.InvariantCulture) + ")";
            }
            else if (local.CurrentEP <= 0)
            {
                label = "NO EP LEFT";
            }
            else if (local.HasManuallyEvolvedThisTurn)
            {
                label = "USED TURN";
            }
            else if (!HasEvolvableUnitOnBoard(local))
            {
                label = "EVOLVE (NO UNIT)";
            }
            else if (!canHumanAct)
            {
                label = "ENEMY TURN";
            }
            else
            {
                label = "EVOLVE (1 EP)";
            }

            if (_evolveButtonLabel != null)
            {
                _evolveButtonLabel.text = label;
            }

            if (_evolveModeButton != null)
            {
                _evolveModeButton.interactable = selecting || _isEvolveLegalNow;
            }

            if (_epOrbButton != null)
            {
                _epOrbButton.interactable = selecting || _isEvolveLegalNow;
            }

            if (_evolveButtonImage != null)
            {
                if (selecting)
                {
                    _evolveButtonImage.color = EvolveActiveModeColor;
                }
                else if (_isEvolveLegalNow)
                {
                    _evolveButtonImage.color = EvolveReadyBaseColor;
                }
                else
                {
                    _evolveButtonImage.color = EvolveDisabledColor;
                }
            }
        }

        private void UpdateEvolveButtonPulse()
        {
            if (_evolveButtonImage == null || !_isEvolveLegalNow || _interactionMode == InteractionMode.SelectEvolveUnit)
            {
                return;
            }

            if (_reducedMotion)
            {
                _evolveButtonImage.color = EvolveReadyBaseColor;
                return;
            }

            float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * (2f * Mathf.PI / 1.4f));
            _evolveButtonImage.color = new Color(
                Mathf.Lerp(EvolveReadyBaseColor.r, EvolveReadyPulseColor.r, wave),
                Mathf.Lerp(EvolveReadyBaseColor.g, EvolveReadyPulseColor.g, wave),
                Mathf.Lerp(EvolveReadyBaseColor.b, EvolveReadyPulseColor.b, wave),
                1f);
        }

        private void UpdateLowHealthAlertPulse()
        {
            if (_gameState == null)
            {
                return;
            }

            float alpha = _reducedMotion
                ? 0.72f
                : Mathf.Lerp(0.35f, 0.92f, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * (2f * Mathf.PI / 1.2f)));

            if (_player0HpAlertEdge != null && _player0HpAlertEdge.gameObject.activeSelf)
            {
                _player0HpAlertEdge.color = new Color(0.95f, 0.22f, 0.22f, alpha);
            }

            if (_player1HpAlertEdge != null && _player1HpAlertEdge.gameObject.activeSelf)
            {
                _player1HpAlertEdge.color = new Color(0.95f, 0.22f, 0.22f, alpha);
            }
        }

        private void RefreshHudLabels()
        {
            if (_turnBannerText != null)
            {
                if (_gameState.MatchResult != MatchResult.Ongoing)
                {
                    _turnBannerText.text = "MATCH OVER — " + _gameState.MatchResult;
                }
                else
                {
                    string ownerLabel = _aiOpponentEnabled
                        ? (_gameState.ActivePlayerIndex == _localPlayerSlot ? "YOUR TURN" : "AI TURN")
                        : ("Player " + (_gameState.ActivePlayerIndex + 1).ToString(CultureInfo.InvariantCulture));

                    _turnBannerText.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} — Turn {1} ({2})",
                        ownerLabel,
                        _gameState.ActivePlayer.TurnNumber,
                        _gameState.CurrentPhase);
                }
            }

            if (_player0StatsText != null)
            {
                _player0StatsText.text = FormatPlayerHud(_gameState.Player0, "YOU");
            }

            if (_player1StatsText != null)
            {
                _player1StatsText.text = FormatPlayerHud(_gameState.Player1, _aiOpponentEnabled ? "AI" : "P2");
            }

            PlayerState local = _gameState.GetPlayer(_localPlayerSlot);
            if (_epOrbStatusText != null)
            {
                string stateTag = _interactionMode == InteractionMode.SelectEvolveUnit
                    ? "SELECT UNIT"
                    : (local.TurnNumber < local.EvoUnlockTurn
                        ? ("LOCKED T" + local.EvoUnlockTurn.ToString(CultureInfo.InvariantCulture))
                        : (local.HasManuallyEvolvedThisTurn
                            ? "USED TURN"
                            : (local.CurrentEP <= 0
                                ? "EMPTY"
                                : (HasEvolvableUnitOnBoard(local) ? "READY!" : "NO UNIT"))));

                _epOrbStatusText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "EP {0}/{1} — {2}",
                    local.CurrentEP,
                    local.MaxEP,
                    stateTag);
            }
        }

        private static bool CanPlayerEvolve(PlayerState player)
        {
            return player != null &&
                   player.TurnNumber >= player.EvoUnlockTurn &&
                   player.CurrentEP > 0 &&
                   !player.HasManuallyEvolvedThisTurn;
        }

        private static CardInstance FindHandCard(PlayerState player, int cardInstanceId)
        {
            if (player == null)
            {
                return null;
            }

            for (int i = 0; i < player.Hand.Count; i++)
            {
                if (player.Hand[i].InstanceId == cardInstanceId)
                {
                    return player.Hand[i];
                }
            }

            return null;
        }

        private void RefreshBoardSlots(TabletopSlotView[] slotViews, PlayerState player)
        {
            if (slotViews == null)
            {
                return;
            }

            for (int i = 0; i < slotViews.Length && i < PlayerState.BoardCapacity; i++)
            {
                TabletopSlotView slotView = slotViews[i];
                if (slotView == null)
                {
                    continue;
                }

                CardInstance occupant = player.Board[i];
                bool isSelected = occupant != null && occupant.InstanceId == _selectedSourceInstanceId;
                bool isExhausted = occupant != null && IsBoardUnitExhausted(player, occupant);
                SlotTargetingState targetingState = ComputeSlotTargetingState(player, occupant);
                slotView.RefreshOccupant(occupant, _cardViewPrefab, isSelected, isExhausted, targetingState, _reducedMotion);
            }
        }

        private bool IsBoardUnitExhausted(PlayerState owner, CardInstance unit)
        {
            if (unit == null || unit.Definition.CardType != CardType.Unit)
            {
                return false;
            }

            if (unit.AttacksUsedThisTurn >= unit.MaxAttacksPerTurn)
            {
                return true;
            }

            bool summonedThisTurn = unit.SummonedOnTurn == owner.TurnNumber;
            if (!summonedThisTurn)
            {
                return false;
            }

            bool hasSpeedKeyword = unit.HasKeyword(KeywordMask.Haste) || unit.HasKeyword(KeywordMask.Rush);
            return !hasSpeedKeyword;
        }

        private SlotTargetingState ComputeSlotTargetingState(PlayerState slotOwner, CardInstance occupant)
        {
            if (_interactionMode == InteractionMode.Default || occupant == null || _gameState == null)
            {
                return SlotTargetingState.None;
            }

            int activeId = _gameState.ActivePlayerIndex;

            if (_interactionMode == InteractionMode.SelectAttackTarget)
            {
                if (slotOwner.PlayerId == activeId)
                {
                    return SlotTargetingState.None;
                }

                bool canAttackTarget = _turnPhaseMachine.ValidateAction(
                    _gameState,
                    PlayerAction.DeclareAttack(activeId, _selectedSourceInstanceId, occupant.InstanceId)).IsValid;

                if (canAttackTarget)
                {
                    return occupant.HasKeyword(KeywordMask.Ward)
                        ? SlotTargetingState.WardBlocker
                        : SlotTargetingState.LegalTarget;
                }

                return SlotTargetingState.IllegalDimmed;
            }

            if (_interactionMode == InteractionMode.SelectPlayTarget)
            {
                bool directValid = _turnPhaseMachine.ValidateAction(
                    _gameState,
                    PlayerAction.PlayCard(activeId, _selectedSourceInstanceId, occupant.InstanceId)).IsValid;

                if (!directValid)
                {
                    int discardFodder = PickDefaultDiscardFodder(_gameState.GetPlayer(activeId), _selectedSourceInstanceId);
                    if (discardFodder != PlayerAction.NoTarget)
                    {
                        directValid = _turnPhaseMachine.ValidateAction(
                            _gameState,
                            PlayerAction.PlayCard(activeId, _selectedSourceInstanceId, discardFodder, occupant.InstanceId)).IsValid;
                    }
                }

                return directValid ? SlotTargetingState.LegalTarget : SlotTargetingState.IllegalDimmed;
            }

            if (_interactionMode == InteractionMode.SelectEvolveUnit)
            {
                if (slotOwner.PlayerId != activeId)
                {
                    return SlotTargetingState.IllegalDimmed;
                }

                bool canEvolve = occupant.Definition.CanEvolve && !occupant.IsEvolved;
                return canEvolve ? SlotTargetingState.LegalTarget : SlotTargetingState.IllegalDimmed;
            }

            return SlotTargetingState.None;
        }

        private void RefreshActivePlayerHand(PlayerState handOwner)
        {
            if (_activePlayerHandContainer == null || _cardViewPrefab == null)
            {
                return;
            }

            for (int i = 0; i < _spawnedHandViews.Count; i++)
            {
                if (_spawnedHandViews[i] != null)
                {
                    Destroy(_spawnedHandViews[i].gameObject);
                }
            }

            _spawnedHandViews.Clear();

            bool canAct = CanHumanActInMainPhase() && handOwner.PlayerId == _gameState.ActivePlayerIndex;
            for (int i = 0; i < handOwner.Hand.Count; i++)
            {
                CardInstance handCard = handOwner.Hand[i];
                CardVisualController view = Instantiate(_cardViewPrefab, _activePlayerHandContainer, false);
                view.SetDisplayMode(CardDisplayMode.Hand);
                view.SetBasePresentationScale(HandCardScale, HandCardHoverScale, HandCardHoverRaisePixels);
                view.Bind(handCard, HandleHandCardClicked, InspectCard);

                EvaluateHandCardPlayability(handOwner, handCard, canAct, out bool isPlayable, out bool hasSufficientMana);
                view.SetPlayableState(isPlayable, hasSufficientMana);
                view.SetSelected(handCard.InstanceId == _selectedSourceInstanceId);
                _spawnedHandViews.Add(view);
            }
        }

        private void EvaluateHandCardPlayability(
            PlayerState owner,
            CardInstance handCard,
            bool isOwnersActionableMainPhase,
            out bool isPlayable,
            out bool hasSufficientMana)
        {
            hasSufficientMana = owner != null && handCard != null && owner.CurrentMana >= handCard.CurrentManaCost;
            if (!isOwnersActionableMainPhase || !hasSufficientMana)
            {
                isPlayable = false;
                return;
            }

            int playerId = owner.PlayerId;
            if (_turnPhaseMachine.ValidateAction(_gameState, PlayerAction.PlayCard(playerId, handCard.InstanceId)).IsValid)
            {
                isPlayable = true;
                return;
            }

            if (owner.Hand.Count > 1)
            {
                int discardCandidate = PickDefaultDiscardFodder(owner, handCard.InstanceId);
                if (discardCandidate != PlayerAction.NoTarget &&
                    _turnPhaseMachine.ValidateAction(_gameState, PlayerAction.PlayCard(playerId, handCard.InstanceId, discardCandidate)).IsValid)
                {
                    isPlayable = true;
                    return;
                }
            }

            isPlayable = HasAnyValidBoardTargetForPlay(playerId, handCard.InstanceId);
        }

        private bool HasAnyValidBoardTargetForPlay(int playerId, int handCardInstanceId)
        {
            PlayerState activePlayer = _gameState.GetPlayer(playerId);
            int discardFodder = activePlayer.Hand.Count > 1
                ? PickDefaultDiscardFodder(activePlayer, handCardInstanceId)
                : PlayerAction.NoTarget;

            for (int p = 0; p < 2; p++)
            {
                PlayerState side = _gameState.GetPlayer(p);
                for (int i = 0; i < PlayerState.BoardCapacity; i++)
                {
                    CardInstance unit = side.Board[i];
                    if (unit == null)
                    {
                        continue;
                    }

                    if (_turnPhaseMachine.ValidateAction(_gameState, PlayerAction.PlayCard(playerId, handCardInstanceId, unit.InstanceId)).IsValid)
                    {
                        return true;
                    }

                    if (discardFodder != PlayerAction.NoTarget &&
                        _turnPhaseMachine.ValidateAction(_gameState, PlayerAction.PlayCard(playerId, handCardInstanceId, discardFodder, unit.InstanceId)).IsValid)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static int PickDefaultDiscardFodder(PlayerState player, int excludedCardInstanceId)
        {
            int bestId = PlayerAction.NoTarget;
            int bestCost = int.MaxValue;

            for (int i = 0; i < player.Hand.Count; i++)
            {
                CardInstance c = player.Hand[i];
                if (c.InstanceId == excludedCardInstanceId)
                {
                    continue;
                }

                if (c.CurrentManaCost < bestCost)
                {
                    bestCost = c.CurrentManaCost;
                    bestId = c.InstanceId;
                }
            }

            return bestId;
        }

        private static int FindFirstBoardUnitInstanceId(PlayerState player)
        {
            for (int i = 0; i < PlayerState.BoardCapacity; i++)
            {
                CardInstance unit = player.Board[i];
                if (unit != null && unit.Definition.CardType == CardType.Unit && !unit.HasKeyword(KeywordMask.Stealth))
                {
                    return unit.InstanceId;
                }
            }

            return PlayerAction.NoTarget;
        }

        private void EnsureHudBindings()
        {
            if (_player0ManaCluster == null || _player1ManaCluster == null)
            {
                ManaGemClusterView[] clusters = GetComponentsInChildren<ManaGemClusterView>(true);
                for (int i = 0; i < clusters.Length; i++)
                {
                    if (clusters[i] == null || clusters[i].gameObject == null) continue;
                    string n = clusters[i].gameObject.name ?? string.Empty;
                    if (_player0ManaCluster == null && n.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0)
                        _player0ManaCluster = clusters[i];
                    else if (_player1ManaCluster == null && n.IndexOf("Enemy", StringComparison.OrdinalIgnoreCase) >= 0)
                        _player1ManaCluster = clusters[i];
                }
            }

            if (_player0EpCluster == null || _player1EpCluster == null)
            {
                EpOrbClusterView[] clusters = GetComponentsInChildren<EpOrbClusterView>(true);
                for (int i = 0; i < clusters.Length; i++)
                {
                    if (clusters[i] == null || clusters[i].gameObject == null) continue;
                    string n = clusters[i].gameObject.name ?? string.Empty;
                    if (_player0EpCluster == null && n.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0)
                        _player0EpCluster = clusters[i];
                    else if (_player1EpCluster == null && n.IndexOf("Enemy", StringComparison.OrdinalIgnoreCase) >= 0)
                        _player1EpCluster = clusters[i];
                }
            }

            if (_player0ResourceRail == null || _player1ResourceRail == null)
            {
                ResourceRailClusterView[] rails = GetComponentsInChildren<ResourceRailClusterView>(true);
                for (int i = 0; i < rails.Length; i++)
                {
                    if (rails[i] == null || rails[i].gameObject == null) continue;
                    string n = rails[i].gameObject.name ?? string.Empty;
                    if (_player0ResourceRail == null && n.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0)
                        _player0ResourceRail = rails[i];
                    else if (_player1ResourceRail == null && n.IndexOf("Enemy", StringComparison.OrdinalIgnoreCase) >= 0)
                        _player1ResourceRail = rails[i];
                }
            }

            if (_player0HpText == null || _player1HpText == null)
            {
                Text[] texts = GetComponentsInChildren<Text>(true);
                for (int i = 0; i < texts.Length; i++)
                {
                    if (texts[i] == null || texts[i].gameObject == null) continue;
                    string n = texts[i].gameObject.name ?? string.Empty;
                    if (_player0HpText == null && string.Equals(n, "PlayerHpText", StringComparison.OrdinalIgnoreCase))
                        _player0HpText = texts[i];
                    else if (_player1HpText == null && string.Equals(n, "EnemyHpText", StringComparison.OrdinalIgnoreCase))
                        _player1HpText = texts[i];
                }
            }

            if (_battleLogPanel == null)
            {
                BattleLogPanelView[] logs = GetComponentsInChildren<BattleLogPanelView>(true);
                if (logs.Length > 0)
                {
                    _battleLogPanel = logs[0];
                }
            }
        }

        private AudioManager ResolveAudioManager()
        {
            return _audioManager != null ? _audioManager : AudioManager.Instance;
        }

        private void PlayUiClick()
        {
            AudioManager audio = ResolveAudioManager();
            if (audio != null)
            {
                audio.PlayButtonClick();
            }
        }

        private void WireButtons()
        {
            if (_endTurnButton != null)
            {
                _endTurnButton.onClick.AddListener(HandleEndTurnClicked);
            }

            if (_evolveModeButton != null)
            {
                _evolveModeButton.onClick.AddListener(HandleEvolveModeClicked);
            }

            if (_epOrbButton != null)
            {
                _epOrbButton.onClick.AddListener(HandleEvolveModeClicked);
            }

            if (_attackEnemyLeaderButton != null)
            {
                _attackEnemyLeaderButton.onClick.AddListener(HandleAttackEnemyLeaderClicked);
            }

            if (_concedeButton != null)
            {
                _concedeButton.onClick.AddListener(HandleConcedeClicked);
            }

            if (_muteToggleButton != null)
            {
                _muteToggleButton.onClick.AddListener(HandleMuteToggleClicked);
            }

            if (_soulcraftSpendButton != null)
            {
                _soulcraftSpendButton.onClick.AddListener(HandleSoulcraftSpendClicked);
            }

            if (_soulcraftSkipButton != null)
            {
                _soulcraftSkipButton.onClick.AddListener(HandleSoulcraftSkipClicked);
            }

            if (_graveyardCloseButton != null)
            {
                _graveyardCloseButton.onClick.AddListener(HandleGraveyardCloseClicked);
            }
        }

        private void UnwireButtons()
        {
            if (_endTurnButton != null)
            {
                _endTurnButton.onClick.RemoveListener(HandleEndTurnClicked);
            }

            if (_evolveModeButton != null)
            {
                _evolveModeButton.onClick.RemoveListener(HandleEvolveModeClicked);
            }

            if (_epOrbButton != null)
            {
                _epOrbButton.onClick.RemoveListener(HandleEvolveModeClicked);
            }

            if (_attackEnemyLeaderButton != null)
            {
                _attackEnemyLeaderButton.onClick.RemoveListener(HandleAttackEnemyLeaderClicked);
            }

            if (_concedeButton != null)
            {
                _concedeButton.onClick.RemoveListener(HandleConcedeClicked);
            }

            if (_muteToggleButton != null)
            {
                _muteToggleButton.onClick.RemoveListener(HandleMuteToggleClicked);
            }

            if (_soulcraftSpendButton != null)
            {
                _soulcraftSpendButton.onClick.RemoveListener(HandleSoulcraftSpendClicked);
            }

            if (_soulcraftSkipButton != null)
            {
                _soulcraftSkipButton.onClick.RemoveListener(HandleSoulcraftSkipClicked);
            }

            if (_graveyardCloseButton != null)
            {
                _graveyardCloseButton.onClick.RemoveListener(HandleGraveyardCloseClicked);
            }
        }

        private void WireSlots(TabletopSlotView[] slots, int ownerPlayerId)
        {
            if (slots == null)
            {
                return;
            }

            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null)
                {
                    slots[i].Initialize(ownerPlayerId, i, HandleBoardSlotClicked, InspectCard);
                }
            }
        }

        private void SetStatusHint(string message)
        {
            if (_statusHintText != null)
            {
                _statusHintText.text = message ?? string.Empty;
            }
        }

        private CardDatabase LoadCardDatabase()
        {
            if (_cardDatabaseAsset != null && _cardDatabaseAsset.Cards.Count > 0)
            {
                return _cardDatabaseAsset.BuildRuntimeDatabase();
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string csvPath = Path.Combine(projectRoot, CardCsvSchema.DefaultRelativeCsvPath);
            CardCsvImportResult result = RuntimeCardCsvLoader.LoadFromFile(csvPath);
            return result.IsSuccess ? result.BuildDatabase() : null;
        }

        private static string FormatPlayerHud(PlayerState p, string label)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} ({1}) | HP {2}/{3} | Mana {4}/{5} | EP {6}/{7} | Souls {8} | Deck {9} | GY {10}",
                label,
                p.MainFaction,
                p.LeaderHealth,
                p.MaxLeaderHealth,
                p.CurrentMana,
                p.MaxMana,
                p.CurrentEP,
                p.MaxEP,
                p.SoulCount,
                p.Deck.Count,
                p.Graveyard.Count);
        }

        private static string FormatEventForLog(GameEvent evt)
        {
            return BattleLogPanelView.TryFormatEvent(evt, null, 0, out string plain, out _)
                ? plain
                : string.Empty;
        }
    }
}
