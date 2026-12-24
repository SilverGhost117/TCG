using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Import;
using Aethercrown.Core.Rules;
using Aethercrown.Core.Simulation;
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
    /// resulting <see cref="GameEvent"/> stream to update Unity UI views.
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
        [SerializeField] private bool _autoResolveOpeningMulligan = true;
        [SerializeField] private float _eventPlaybackIntervalSeconds = 0.08f;

        [Header("Board Slots (5 per Player)")]
        [SerializeField] private TabletopSlotView[] _player0BoardSlots = new TabletopSlotView[PlayerState.BoardCapacity];
        [SerializeField] private TabletopSlotView[] _player1BoardSlots = new TabletopSlotView[PlayerState.BoardCapacity];

        [Header("Hand Container")]
        [SerializeField] private RectTransform _activePlayerHandContainer = null;

        [Header("HUD Labels")]
        [SerializeField] private Text _turnBannerText = null;
        [SerializeField] private Text _player0StatsText = null;
        [SerializeField] private Text _player1StatsText = null;
        [SerializeField] private Text _statusHintText = null;
        [SerializeField] private Text _eventLogText = null;

        [Header("Action Buttons")]
        [SerializeField] private Button _endTurnButton = null;
        [SerializeField] private Button _evolveModeButton = null;
        [SerializeField] private Button _attackEnemyLeaderButton = null;
        [SerializeField] private Button _concedeButton = null;

        private readonly TurnPhaseMachine _turnPhaseMachine = new TurnPhaseMachine();
        private readonly Queue<GameEvent> _eventPlaybackQueue = new Queue<GameEvent>();
        private readonly List<string> _recentEventLogLines = new List<string>(16);
        private readonly List<CardVisualController> _spawnedHandViews = new List<CardVisualController>(PlayerState.MaxHandSize);

        private CardDatabase _cardDatabase;
        private GameState _gameState;
        private InteractionMode _interactionMode = InteractionMode.Default;
        private int _selectedSourceInstanceId = PlayerAction.NoTarget;
        private float _playbackTimer;

        /// <summary>Gets the read-only current GameState snapshot.</summary>
        public GameState CurrentGameState => _gameState;

        private void Awake()
        {
            WireButtons();
            WireSlots(_player0BoardSlots, 0);
            WireSlots(_player1BoardSlots, 1);
        }

        private void Start()
        {
            InitializeDefaultMatch();
        }

        private void OnDestroy()
        {
            if (_endTurnButton != null)
            {
                _endTurnButton.onClick.RemoveListener(HandleEndTurnClicked);
            }

            if (_evolveModeButton != null)
            {
                _evolveModeButton.onClick.RemoveListener(HandleEvolveModeClicked);
            }

            if (_attackEnemyLeaderButton != null)
            {
                _attackEnemyLeaderButton.onClick.RemoveListener(HandleAttackEnemyLeaderClicked);
            }

            if (_concedeButton != null)
            {
                _concedeButton.onClick.RemoveListener(HandleConcedeClicked);
            }
        }

        private void Update()
        {
            if (_eventPlaybackQueue.Count == 0)
            {
                return;
            }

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
        }

        /// <summary>
        /// Loads the card database (from Inspector asset or Docs/CARD_DATABASE.csv) and boots a starter match.
        /// </summary>
        public void InitializeDefaultMatch()
        {
            _cardDatabase = LoadCardDatabase();
            if (_cardDatabase == null || _cardDatabase.Count == 0)
            {
                SetStatusHint("Unable to load CardDatabase. Ensure Docs/CARD_DATABASE.csv or CardDatabaseAsset is configured.");
                return;
            }

            List<string> solaraDeck = BuildStarter40CardDeck(_cardDatabase, Faction.Solara);
            List<string> umbralDeck = BuildStarter40CardDeck(_cardDatabase, Faction.Umbral);

            _gameState = _turnPhaseMachine.CreateMatch(
                _cardDatabase,
                Faction.Solara,
                solaraDeck,
                Faction.Umbral,
                umbralDeck,
                _defaultMatchSeed,
                out List<GameEvent> setupEvents);

            EnqueueEvents(setupEvents);

            if (_autoResolveOpeningMulligan && _gameState.CurrentPhase == TurnPhase.Mulligan)
            {
                SubmitPlayerAction(PlayerAction.SubmitMulligan(0, Array.Empty<int>()));
                SubmitPlayerAction(PlayerAction.SubmitMulligan(1, Array.Empty<int>()));
            }

            RefreshTabletopVisuals();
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

        private void HandleHandCardClicked(int cardInstanceId)
        {
            if (_gameState == null || _gameState.CurrentPhase != TurnPhase.Main)
            {
                return;
            }

            int activePlayerId = _gameState.ActivePlayerIndex;
            PlayerAction directPlay = PlayerAction.PlayCard(activePlayerId, cardInstanceId);
            if (_turnPhaseMachine.ValidateAction(_gameState, directPlay).IsValid)
            {
                SubmitPlayerAction(directPlay);
            }
            else
            {
                ActionValidationResult validation = _turnPhaseMachine.ValidateAction(_gameState, directPlay);
                SetStatusHint(validation.Reason);
            }
        }

        private void HandleBoardSlotClicked(int ownerPlayerId, int slotIndex, int occupantInstanceId)
        {
            if (_gameState == null || _gameState.CurrentPhase != TurnPhase.Main)
            {
                return;
            }

            int activeId = _gameState.ActivePlayerIndex;

            if (_interactionMode == InteractionMode.SelectEvolveUnit)
            {
                if (ownerPlayerId == activeId && occupantInstanceId != PlayerAction.NoTarget)
                {
                    SubmitPlayerAction(PlayerAction.EvolveUnit(activeId, occupantInstanceId));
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
            if (_gameState == null || _gameState.CurrentPhase != TurnPhase.Main)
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
            if (_gameState == null || _gameState.CurrentPhase != TurnPhase.Main)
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
                _interactionMode = InteractionMode.SelectEvolveUnit;
                _selectedSourceInstanceId = PlayerAction.NoTarget;
                SetStatusHint("Select an allied Unit on your board to Evolve (1 EP).");
            }

            RefreshTabletopVisuals();
        }

        private void HandleEndTurnClicked()
        {
            if (_gameState == null)
            {
                return;
            }

            SubmitPlayerAction(PlayerAction.EndTurn(_gameState.ActivePlayerIndex));
        }

        private void HandleConcedeClicked()
        {
            if (_gameState == null)
            {
                return;
            }

            SubmitPlayerAction(PlayerAction.Concede(_gameState.ActivePlayerIndex));
        }

        private void ClearSelection()
        {
            _interactionMode = InteractionMode.Default;
            _selectedSourceInstanceId = PlayerAction.NoTarget;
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
            RefreshActivePlayerHand(_gameState.ActivePlayer);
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
                    _turnBannerText.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "Player {0} Turn {1} ({2})",
                        _gameState.ActivePlayerIndex + 1,
                        _gameState.ActivePlayer.TurnNumber,
                        _gameState.CurrentPhase);
                }
            }

            if (_player0StatsText != null)
            {
                _player0StatsText.text = FormatPlayerHud(_gameState.Player0);
            }

            if (_player1StatsText != null)
            {
                _player1StatsText.text = FormatPlayerHud(_gameState.Player1);
            }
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

        private void RefreshActivePlayerHand(PlayerState activePlayer)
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

            for (int i = 0; i < activePlayer.Hand.Count; i++)
            {
                CardInstance handCard = activePlayer.Hand[i];
                CardVisualController view = Instantiate(_cardViewPrefab, _activePlayerHandContainer, false);
                view.Bind(handCard, HandleHandCardClicked);
                view.SetSelected(handCard.InstanceId == _selectedSourceInstanceId);
                _spawnedHandViews.Add(view);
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

            if (_attackEnemyLeaderButton != null)
            {
                _attackEnemyLeaderButton.onClick.AddListener(HandleAttackEnemyLeaderClicked);
            }

            if (_concedeButton != null)
            {
                _concedeButton.onClick.AddListener(HandleConcedeClicked);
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
                    slots[i].Initialize(ownerPlayerId, i, HandleBoardSlotClicked);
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

        private static List<string> BuildStarter40CardDeck(CardDatabase db, Faction mainFaction)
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

        private static string FormatPlayerHud(PlayerState p)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "P{0} ({1}) | HP {2}/{3} | Mana {4}/{5} | EP {6}/{7} | Souls {8} | Deck {9} | Hand {10}",
                p.PlayerId + 1,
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
