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
using UnityEngine.UI;

namespace Aethercrown.Unity.Tabletop
{
    /// <summary>
    /// Root tabletop controller for Match.unity.
    /// Strictly enforces STUDIO_RULES.md: NEVER mutates GameState directly; submits immutable
    /// <see cref="PlayerAction"/> commands to <see cref="TurnPhaseMachine"/> and plays back the
    /// resulting <see cref="GameEvent"/> stream to drive Unity UI, VFX juice, and AudioManager.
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

        [Header("Data & Prefab References")]
        [SerializeField] private CardDatabaseAsset _cardDatabaseAsset = null;
        [SerializeField] private CardVisualController _cardViewPrefab = null;
        [SerializeField] private ulong _defaultMatchSeed = 20261224UL;
        [SerializeField] private bool _autoStartDefaultMatchOnStart = false;
        [SerializeField] private bool _autoResolveOpeningMulligan = false;
        [SerializeField] private float _eventPlaybackIntervalSeconds = 0.08f;
        [SerializeField] private float _aiActionDelaySeconds = 0.45f;

        [Header("Polish & Companion Controllers")]
        [SerializeField] private MatchVfxJuiceController _vfxJuiceController = null;
        [SerializeField] private AudioManager _audioManager = null;
        [SerializeField] private CardInspectorView _cardInspectorView = null;

        [Header("Board Slots (5 per Player)")]
        [SerializeField] private TabletopSlotView[] _player0BoardSlots = new TabletopSlotView[PlayerState.BoardCapacity];
        [SerializeField] private TabletopSlotView[] _player1BoardSlots = new TabletopSlotView[PlayerState.BoardCapacity];

        [Header("Hand & Leader Anchors")]
        [SerializeField] private RectTransform _activePlayerHandContainer = null;
        [SerializeField] private RectTransform _player0LeaderAnchor = null;
        [SerializeField] private RectTransform _player1LeaderAnchor = null;
        [SerializeField] private RectTransform _player0DeckAnchor = null;

        [Header("HUD Labels")]
        [SerializeField] private Text _turnBannerText = null;
        [SerializeField] private Text _player0StatsText = null;
        [SerializeField] private Text _player1StatsText = null;
        [SerializeField] private Text _statusHintText = null;
        [SerializeField] private Text _eventLogText = null;
        [SerializeField] private Text _epOrbStatusText = null;
        [SerializeField] private Text _activeManaReadoutText = null;

        [Header("Compact P0 / P1 Counters")]
        [SerializeField] private Text _player0HpCounterText = null;
        [SerializeField] private Text _player0ManaCounterText = null;
        [SerializeField] private Text _player0DeckCounterText = null;
        [SerializeField] private Text _player0SoulCounterText = null;
        [SerializeField] private Text _player1HpCounterText = null;
        [SerializeField] private Text _player1ManaCounterText = null;
        [SerializeField] private Text _player1DeckCounterText = null;
        [SerializeField] private Text _player1SoulCounterText = null;

        [Header("Action Buttons & EP Orb")]
        [SerializeField] private Button _endTurnButton = null;
        [SerializeField] private Button _evolveModeButton = null;
        [SerializeField] private Button _epOrbButton = null;
        [SerializeField] private Button _attackEnemyLeaderButton = null;
        [SerializeField] private Button _concedeButton = null;

        [Header("Optional Soulcraft Confirm/Skip Prompt")]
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

        /// <summary>Gets the read-only current GameState snapshot.</summary>
        public GameState CurrentGameState => _gameState;

        /// <summary>Gets the loaded read-only CardDatabase.</summary>
        public CardDatabase CardDatabase => _cardDatabase;

        /// <summary>Gets the currently selected Mulligan replacement instance IDs (0..3).</summary>
        public IReadOnlyList<int> SelectedMulliganIds => _mulliganReplacementIds;

        /// <summary>Gets whether the lightweight confirm/skip Soulcraft prompt is awaiting a human decision.</summary>
        public bool HasPendingSoulcraftPrompt => _pendingSoulcraftAction != null;

        /// <summary>Gets the Soul cost of the currently pending Soulcraft prompt (0 when idle).</summary>
        public int PendingSoulcraftCost => _pendingSoulcraftCost;

        /// <summary>Raised when a match concludes and its MatchEndedEvent finishes playback.</summary>
        public event Action<MatchResult, string> OnMatchEnded;

        /// <summary>Raised when Mulligan completes and Turn 1 Main Phase begins.</summary>
        public event Action OnMulliganCompleted;

        private void Awake()
        {
            WireButtons();
            WireSlots(_player0BoardSlots, 0);
            WireSlots(_player1BoardSlots, 1);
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
        }

        private void Update()
        {
            if (_vfxJuiceController != null && _vfxJuiceController.IsInHitstop)
            {
                return;
            }

            if (_eventPlaybackQueue.Count > 0)
            {
                _playbackTimer -= Time.deltaTime;
                if (_playbackTimer > 0f)
                {
                    return;
                }

                GameEvent nextEvent = _eventPlaybackQueue.Dequeue();
                HandleEventPlayback(nextEvent);
                _playbackTimer = _eventPlaybackIntervalSeconds;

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
                _aiThinkTimer -= Time.deltaTime;
                if (_aiThinkTimer <= 0f)
                {
                    int aiSlot = _gameState.ActivePlayerIndex;
                    PlayerAction aiAction = _aiAgent.DecideNextAction(_gameState, aiSlot);
                    if (!SubmitPlayerAction(aiAction))
                    {
                        SubmitPlayerAction(PlayerAction.EndTurn(aiSlot));
                    }

                    _aiThinkTimer = _aiActionDelaySeconds;
                }
            }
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
            _aiThinkTimer = _aiActionDelaySeconds;
            ClearSelection();

            _gameState = _turnPhaseMachine.CreateMatch(
                _cardDatabase,
                playerFaction,
                playerDeck,
                aiFaction,
                aiDeck,
                resolvedSeed,
                out List<GameEvent> setupEvents);

            EnqueueEvents(setupEvents);

            AudioManager audio = ResolveAudioManager();
            if (audio != null)
            {
                audio.PlayMatchBgm();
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
            RefreshTabletopVisuals();
            return true;
        }

        /// <summary>Updates the read-only Card Inspector panel for hover/focus preview.</summary>
        public void InspectCard(CardData card, bool isEvolved)
        {
            if (_cardInspectorView != null)
            {
                _cardInspectorView.ShowCard(card, isEvolved);
            }
        }

        /// <summary>
        /// Submits a human <see cref="PlayerAction"/>, pausing for the lightweight confirm/skip Soulcraft prompt
        /// when the card has an affordable <c>SpendSoul(X)</c> clause and the prompt UI is active;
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
                        "SOULCRAFT {0}\n{1}: Spend {0} Souls (You have {2}) to activate bonus effect, or Save Souls?",
                        soulCost,
                        cardDef.CardName,
                        currentSouls);
                }

                SetStatusHint("Choose Spend Souls or Save Souls to resolve " + cardDef.CardName + ".");
                return true;
            }

            return SubmitPlayerAction(action);
        }

        /// <summary>
        /// Completes the pending Soulcraft modal prompt with either <c>true</c> (Spend Souls) or <c>false</c> (Save Souls).
        /// </summary>
        public bool ResolvePendingSoulcraftPrompt(bool spendSouls)
        {
            if (_pendingSoulcraftAction == null)
            {
                return false;
            }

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

            // If card requires a Discard fodder (e.g., Pyroclast Discard(1)), try picking another hand card cleanly.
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

            // Otherwise check if targeting an enemy/ally board unit makes this card playable.
            if (HasAnyValidBoardTargetForPlay(activePlayerId, cardInstanceId))
            {
                _interactionMode = InteractionMode.SelectPlayTarget;
                _selectedSourceInstanceId = cardInstanceId;
                SetStatusHint("Select a Unit on the battlefield as the target for " + (handCard != null ? handCard.Definition.CardName : "this card") + ".");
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

                    // Try combining with secondary discard fodder if required.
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
                        // Auto-pick first valid enemy unit if OnEvolve requires an explicit target.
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
                _interactionMode = InteractionMode.SelectAttackTarget;
                _selectedSourceInstanceId = occupantInstanceId;
                SetStatusHint("Select an enemy Unit or Enemy Leader to attack.");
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
                SubmitPlayerAction(PlayerAction.DeclareAttack(_gameState.ActivePlayerIndex, _selectedSourceInstanceId, PlayerAction.NoTarget));
            }
        }

        private void HandleEvolveModeClicked()
        {
            if (!CanHumanActInMainPhase() || HasPendingSoulcraftPrompt)
            {
                return;
            }

            if (_interactionMode == InteractionMode.SelectEvolveUnit)
            {
                ClearSelection();
                SetStatusHint(string.Empty);
            }
            else
            {
                PlayerState player = _gameState.GetPlayer(_gameState.ActivePlayerIndex);
                if (!CanPlayerEvolve(player))
                {
                    SetStatusHint("Evolution not available right now (requires unlocked turn, >= 1 EP, and 1 evolve/turn).");
                    return;
                }

                _interactionMode = InteractionMode.SelectEvolveUnit;
                _selectedSourceInstanceId = PlayerAction.NoTarget;
                SetStatusHint("EP Orb Active — Click an allied Unit on your board to Ascend (1 EP).");
            }

            RefreshTabletopVisuals();
        }

        private void HandleEndTurnClicked()
        {
            if (!CanHumanActInMainPhase())
            {
                return;
            }

            ClearPendingSoulcraftPrompt();
            SubmitPlayerAction(PlayerAction.EndTurn(_gameState.ActivePlayerIndex));
        }

        private void HandleConcedeClicked()
        {
            if (_gameState == null || _gameState.MatchResult != MatchResult.Ongoing)
            {
                return;
            }

            ClearPendingSoulcraftPrompt();
            SubmitPlayerAction(PlayerAction.Concede(_localPlayerSlot));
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

            // 3. Append readable match log line.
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

            // 4. Notify flow controller once MatchEndedEvent plays out.
            if (evt is MatchEndedEvent ended && !_matchEndedNotified)
            {
                _matchEndedNotified = true;
                OnMatchEnded?.Invoke(ended.Result, ended.Reason);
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

            RefreshHudLabels();
            RefreshBoardSlots(_player0BoardSlots, _gameState.Player0);
            RefreshBoardSlots(_player1BoardSlots, _gameState.Player1);
            // Always show the human player's hand when playing vs. AI; fallback to active player in hotseat.
            PlayerState handOwner = _aiOpponentEnabled ? _gameState.GetPlayer(_localPlayerSlot) : _gameState.ActivePlayer;
            RefreshActivePlayerHand(handOwner);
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

            // Dedicated always-visible Mana readout next to EP Orb & End Turn button
            PlayerState active = _gameState.ActivePlayer;
            if (_activeManaReadoutText != null)
            {
                _activeManaReadoutText.text = FormatActiveManaReadout(active);
            }

            // Compact P0 & P1 HP, Mana, Deck, and Soul counters updated directly from GameState
            RefreshCompactPlayerCounters(
                _gameState.Player0,
                _player0HpCounterText,
                _player0ManaCounterText,
                _player0DeckCounterText,
                _player0SoulCounterText);
            RefreshCompactPlayerCounters(
                _gameState.Player1,
                _player1HpCounterText,
                _player1ManaCounterText,
                _player1DeckCounterText,
                _player1SoulCounterText);

            PlayerState local = _gameState.GetPlayer(_localPlayerSlot);
            if (_epOrbStatusText != null)
            {
                string stateTag = _interactionMode == InteractionMode.SelectEvolveUnit
                    ? "SELECT UNIT"
                    : (CanPlayerEvolve(local) ? "READY" : ("T" + local.EvoUnlockTurn.ToString(CultureInfo.InvariantCulture) + " UNLOCK"));

                _epOrbStatusText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "EP {0}/{1}\n{2}",
                    local.CurrentEP,
                    local.MaxEP,
                    stateTag);
            }
        }

        /// <summary>Formats the dedicated active-player Mana readout (e.g. "Mana: 1 / 1").</summary>
        public static string FormatActiveManaReadout(PlayerState player)
        {
            if (player == null)
            {
                return "Mana: 0 / 0";
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "Mana: {0} / {1}",
                player.CurrentMana,
                player.MaxMana);
        }

        /// <summary>
        /// Read-only playability check for a hand card: verifies active Main phase, sufficient
        /// <c>CurrentMana</c>, Core <see cref="TurnPhaseMachine.ValidateAction"/>, and required
        /// legal board/discard targets for targeted Spells so unplayable hand cards dim clearly.
        /// </summary>
        public static bool EvaluateHandCardPlayability(
            GameState state,
            TurnPhaseMachine machine,
            PlayerState handOwner,
            CardInstance handCard,
            out bool hasSufficientMana)
        {
            hasSufficientMana = handOwner != null && handCard != null && handOwner.CurrentMana >= handCard.CurrentManaCost;
            if (state == null || machine == null || handOwner == null || handCard == null)
            {
                return false;
            }

            if (state.MatchResult != MatchResult.Ongoing
                || state.CurrentPhase != TurnPhase.Main
                || state.ActivePlayerIndex != handOwner.PlayerId
                || !hasSufficientMana)
            {
                return false;
            }

            PlayerAction direct = PlayerAction.PlayCard(handOwner.PlayerId, handCard.InstanceId);
            if (!machine.ValidateAction(state, direct).IsValid)
            {
                return false;
            }

            if (HasMissingLegalTargetsOrDiscardFodder(state, handOwner, handCard))
            {
                return false;
            }

            return true;
        }

        private static void RefreshCompactPlayerCounters(
            PlayerState player,
            Text hpText,
            Text manaText,
            Text deckText,
            Text soulText)
        {
            if (player == null)
            {
                return;
            }

            if (hpText != null)
            {
                hpText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "HP {0}/{1}",
                    player.LeaderHealth,
                    player.MaxLeaderHealth);
            }

            if (manaText != null)
            {
                manaText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Mana {0}/{1}",
                    player.CurrentMana,
                    player.MaxMana);
            }

            if (deckText != null)
            {
                deckText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Deck {0}",
                    player.Deck.Count);
            }

            if (soulText != null)
            {
                soulText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Souls {0}",
                    player.SoulCount);
            }
        }

        private static bool HasMissingLegalTargetsOrDiscardFodder(GameState state, PlayerState owner, CardInstance card)
        {
            if (card.Definition.CardType != CardType.Spell)
            {
                return false;
            }

            IReadOnlyList<string> scripts = card.Definition.BaseEffectScripts;
            if (scripts == null || scripts.Count == 0)
            {
                return false;
            }

            bool hasAnyClause = false;
            bool requiresEnemyUnitTarget = true;
            bool requiresAllyUnitTarget = true;
            bool requiresUnevolvedAllyTarget = true;

            for (int i = 0; i < scripts.Count; i++)
            {
                string rawClause = scripts[i];
                if (!EffectScriptParser.ClauseMatchesTrigger(rawClause, TriggerType.OnPlay))
                {
                    continue;
                }

                EffectClause clause = EffectScriptParser.ParseClause(rawClause);
                if (clause.Commands.Count == 0)
                {
                    continue;
                }

                hasAnyClause = true;
                bool clauseNeedsEnemy = false;
                bool clauseNeedsAlly = false;
                bool clauseNeedsUnevolvedAlly = false;

                for (int c = 0; c < clause.Commands.Count; c++)
                {
                    EffectCommandNode cmd = clause.Commands[c];
                    switch (cmd.CommandType)
                    {
                        case EffectCommandType.Discard:
                            if (owner.Hand.Count - 1 < cmd.IntArg0)
                            {
                                return true;
                            }

                            break;

                        case EffectCommandType.DamageUnit:
                        case EffectCommandType.DestroyUnit:
                        case EffectCommandType.BounceEnemy:
                            clauseNeedsEnemy = true;
                            break;

                        case EffectCommandType.BuffAlly:
                        case EffectCommandType.HealUnit:
                        case EffectCommandType.BounceAlly:
                            clauseNeedsAlly = true;
                            break;

                        case EffectCommandType.EvolveAlly:
                            clauseNeedsAlly = true;
                            clauseNeedsUnevolvedAlly = true;
                            break;
                    }
                }

                if (!clauseNeedsEnemy)
                {
                    requiresEnemyUnitTarget = false;
                }

                if (!clauseNeedsAlly)
                {
                    requiresAllyUnitTarget = false;
                }

                if (!clauseNeedsUnevolvedAlly)
                {
                    requiresUnevolvedAllyTarget = false;
                }
            }

            if (!hasAnyClause)
            {
                return false;
            }

            if (requiresEnemyUnitTarget)
            {
                PlayerState opponent = state.GetOpponent(owner.PlayerId);
                if (FindFirstBoardUnitInstanceId(opponent) == PlayerAction.NoTarget)
                {
                    return true;
                }
            }

            if (requiresAllyUnitTarget)
            {
                bool foundAlly = false;
                for (int slot = 0; slot < PlayerState.BoardCapacity; slot++)
                {
                    CardInstance unit = owner.Board[slot];
                    if (unit == null || unit.Definition.CardType != CardType.Unit)
                    {
                        continue;
                    }

                    if (!requiresUnevolvedAllyTarget || !unit.IsEvolved)
                    {
                        foundAlly = true;
                        break;
                    }
                }

                if (!foundAlly)
                {
                    return true;
                }
            }

            return false;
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
                slotView.RefreshOccupant(occupant, _cardViewPrefab, isSelected);
            }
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

            for (int i = 0; i < handOwner.Hand.Count; i++)
            {
                CardInstance handCard = handOwner.Hand[i];
                CardVisualController view = Instantiate(_cardViewPrefab, _activePlayerHandContainer, false);
                view.Bind(handCard, HandleHandCardClicked, InspectCard);
                bool isPlayable = EvaluateHandCardPlayability(_gameState, _turnPhaseMachine, handOwner, handCard, out bool hasSufficientMana);
                view.SetPlayableState(isPlayable, hasSufficientMana);
                view.SetSelected(handCard.InstanceId == _selectedSourceInstanceId);
                _spawnedHandViews.Add(view);
            }
        }

        private bool HasAnyValidBoardTargetForPlay(int playerId, int handCardInstanceId)
        {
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

        private AudioManager ResolveAudioManager()
        {
            return _audioManager != null ? _audioManager : AudioManager.Instance;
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

            if (_soulcraftSpendButton != null)
            {
                _soulcraftSpendButton.onClick.AddListener(HandleSoulcraftSpendClicked);
            }

            if (_soulcraftSkipButton != null)
            {
                _soulcraftSkipButton.onClick.AddListener(HandleSoulcraftSkipClicked);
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

            if (_soulcraftSpendButton != null)
            {
                _soulcraftSpendButton.onClick.RemoveListener(HandleSoulcraftSpendClicked);
            }

            if (_soulcraftSkipButton != null)
            {
                _soulcraftSkipButton.onClick.RemoveListener(HandleSoulcraftSkipClicked);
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
                "{0} ({1}) | HP {2}/{3} | Mana {4}/{5} | EP {6}/{7} | Souls {8} | Deck {9} | Hand {10}",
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
                p.Hand.Count);
        }

        private static string FormatEventForLog(GameEvent evt)
        {
            switch (evt)
            {
                case TurnStartedEvent turn:
                    return string.Format(CultureInfo.InvariantCulture, "Turn {0} started (P{1})", turn.TurnNumber, turn.PlayerId + 1);
                case CardPlayedEvent played:
                    return string.Format(CultureInfo.InvariantCulture, "P{0} played {1} ({2} Mana)", played.PlayerId + 1, played.CardId, played.ManaPaid);
                case UnitEvolvedEvent evo:
                    return string.Format(CultureInfo.InvariantCulture, "P{0} evolved {1} ({2}/{3})", evo.PlayerId + 1, evo.CardId, evo.NewAttack, evo.NewHealth);
                case AttackDeclaredEvent atk:
                    return atk.TargetInstanceId == PlayerAction.NoTarget
                        ? string.Format(CultureInfo.InvariantCulture, "Unit #{0} attacks P{1} Leader", atk.AttackerInstanceId, atk.TargetPlayerId + 1)
                        : string.Format(CultureInfo.InvariantCulture, "Unit #{0} attacks Unit #{1}", atk.AttackerInstanceId, atk.TargetInstanceId);
                case EffectCommandResolvedEvent cmd:
                    return cmd.ToString();
                case CardDestroyedEvent dead:
                    return string.Format(CultureInfo.InvariantCulture, "{0} (#{1}) destroyed ({2})", dead.CardId, dead.CardInstanceId, dead.Reason);
                case MatchEndedEvent ended:
                    return string.Format(CultureInfo.InvariantCulture, "MATCH ENDED: {0} ({1})", ended.Result, ended.Reason);
                default:
                    return string.Empty;
            }
        }
    }
}
