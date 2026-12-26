using System;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace Aethercrown.Unity.Tabletop
{
    /// <summary>
    /// Presentation-only view for one of the 5 battlefield slots (Slot 0..4) per player.
    /// Hosts an instantiated PF_CardView in <see cref="CardDisplayMode.Board"/> mode, renders the
    /// slot-local Evolved board aura (Spec §2: shared soft-glow sprite tinted per faction, 2.4s breathing
    /// pulse 35-55% opacity, static 45% under reduced-motion, suppressed during targeting states),
    /// and forwards click intent to <see cref="MatchTabletopController"/>.
    /// </summary>
    public sealed class TabletopSlotView : MonoBehaviour
    {
        private const float AuraPulsePeriodSeconds = 2.4f;
        private const float AuraMinAlpha = 0.35f;
        private const float AuraMaxAlpha = 0.55f;
        private const float AuraReducedMotionAlpha = 0.45f;

        [SerializeField] private int _ownerPlayerId = 0;
        [SerializeField] private int _slotIndex = 0;
        [SerializeField] private RectTransform _cardAnchor = null;
        [SerializeField] private Image _slotHighlightImage = null;
        [SerializeField] private Image _evolvedAuraSlotImage = null;
        [SerializeField] private Image _wardDomeOverlay = null;
        [SerializeField] private Image _illegalDimOverlay = null;
        [SerializeField] private Button _slotButton = null;

        private static readonly Color DefaultSelectedHighlightColor = new Color(1.00f, 0.88f, 0.35f, 0.90f);
        private static readonly Color DefaultLegalTargetHighlightColor = new Color(1.00f, 1.00f, 1.00f, 0.95f);

        [Header("Targeting Highlight Palette")]
        [SerializeField] private Color _selectedHighlightColor = new Color(1.00f, 0.88f, 0.35f, 0.90f);
        [SerializeField] private Color _legalTargetHighlightColor = new Color(1.00f, 1.00f, 1.00f, 0.95f);

        private CardVisualController _occupantView;
        private int _occupantInstanceId = PlayerAction.NoTarget;
        private bool _occupantIsEvolved;
        private Faction _occupantFaction = Faction.Neutral;
        private SlotTargetingState _targetingState = SlotTargetingState.None;
        private bool _reducedMotion;
        private Action<int, int, int> _onSlotClicked;
        private Action<CardData, bool> _onCardHovered;

        /// <summary>Gets the seat index (0 or 1) that owns this slot.</summary>
        public int OwnerPlayerId => _ownerPlayerId;

        /// <summary>Gets the 0..4 slot index.</summary>
        public int SlotIndex => _slotIndex;

        /// <summary>Gets the occupant's runtime InstanceId, or -1 if empty.</summary>
        public int OccupantInstanceId => _occupantInstanceId;

        /// <summary>Gets the anchor RectTransform used for VFX lunges and popups.</summary>
        public RectTransform CardAnchorRect => _cardAnchor;

        /// <summary>Gets the currently bound card visual controller, or null when empty.</summary>
        public CardVisualController OccupantView => _occupantView;

        /// <summary>Gets the current targeting override state on this slot.</summary>
        public SlotTargetingState TargetingState => _targetingState;

        /// <summary>Gets whether the slot-local Evolved board aura is currently active and unsuppressed.</summary>
        public bool IsEvolvedAuraVisible => _evolvedAuraSlotImage != null && _evolvedAuraSlotImage.enabled;

        private void Awake()
        {
            if (_slotButton != null)
            {
                _slotButton.onClick.AddListener(HandleSlotClicked);
            }
        }

        private void OnDestroy()
        {
            if (_slotButton != null)
            {
                _slotButton.onClick.RemoveListener(HandleSlotClicked);
            }
        }

        private void Update()
        {
            if (_evolvedAuraSlotImage == null || !_evolvedAuraSlotImage.enabled)
            {
                return;
            }

            float alpha;
            if (_reducedMotion)
            {
                alpha = AuraReducedMotionAlpha;
            }
            else
            {
                float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * (2f * Mathf.PI / AuraPulsePeriodSeconds));
                alpha = Mathf.Lerp(AuraMinAlpha, AuraMaxAlpha, wave);
            }

            _evolvedAuraSlotImage.color = CardFrameTheme.GetFactionBoardAuraColor(_occupantFaction, alpha);
        }

        /// <summary>
        /// Initializes callback wiring for this tabletop slot.
        /// </summary>
        public void Initialize(
            int ownerPlayerId,
            int slotIndex,
            Action<int, int, int> onSlotClicked,
            Action<CardData, bool> onCardHovered = null)
        {
            _ownerPlayerId = ownerPlayerId;
            _slotIndex = slotIndex;
            _onSlotClicked = onSlotClicked;
            _onCardHovered = onCardHovered;
        }

        /// <summary>
        /// Updates the displayed occupant card from a read-only <see cref="CardInstance"/> snapshot.
        /// </summary>
        public void RefreshOccupant(
            CardInstance occupant,
            CardVisualController cardViewPrefab,
            bool isSelected,
            bool isExhausted = false,
            SlotTargetingState targetingState = SlotTargetingState.None,
            bool reducedMotion = false)
        {
            _targetingState = targetingState;
            _reducedMotion = reducedMotion;

            if (occupant == null)
            {
                _occupantInstanceId = PlayerAction.NoTarget;
                _occupantIsEvolved = false;
                _occupantFaction = Faction.Neutral;
                if (_occupantView != null)
                {
                    Destroy(_occupantView.gameObject);
                    _occupantView = null;
                }

                ApplySlotAuraAndTargeting(isSelected);
                return;
            }

            _occupantInstanceId = occupant.InstanceId;
            _occupantIsEvolved = occupant.IsEvolved;
            _occupantFaction = occupant.Definition.Faction;

            if (_occupantView == null && cardViewPrefab != null)
            {
                Transform parent = _cardAnchor != null ? _cardAnchor : transform;
                _occupantView = Instantiate(cardViewPrefab, parent, false);
            }

            if (_occupantView != null)
            {
                _occupantView.SetDisplayMode(CardDisplayMode.Board);
                _occupantView.SetBasePresentationScale(0.78f, 0.78f, 0f);
                _occupantView.Bind(occupant, HandleCardClicked, _onCardHovered);
                _occupantView.SetExhaustedState(isExhausted);
                _occupantView.SetSelected(isSelected);
            }

            ApplySlotAuraAndTargeting(isSelected);
        }

        /// <summary>
        /// Toggles visual highlight border on this slot.
        /// </summary>
        public void SetHighlight(bool highlighted)
        {
            if (_slotHighlightImage != null)
            {
                _slotHighlightImage.enabled = highlighted;
                if (highlighted)
                {
                    _slotHighlightImage.color = _selectedHighlightColor.a > 0.01f ? _selectedHighlightColor : DefaultSelectedHighlightColor;
                }
            }
        }

        private void ApplySlotAuraAndTargeting(bool isSelected)
        {
            // Spec §2: Targeting states override decoration and suppress the Evolved board aura pulse.
            bool showAura = _occupantIsEvolved && _targetingState == SlotTargetingState.None;
            if (_evolvedAuraSlotImage != null)
            {
                _evolvedAuraSlotImage.enabled = showAura;
                if (showAura)
                {
                    _evolvedAuraSlotImage.color = CardFrameTheme.GetFactionBoardAuraColor(_occupantFaction, AuraReducedMotionAlpha);
                }
            }

            if (_wardDomeOverlay != null)
            {
                _wardDomeOverlay.enabled = _targetingState == SlotTargetingState.WardBlocker;
            }

            if (_illegalDimOverlay != null)
            {
                _illegalDimOverlay.enabled = _targetingState == SlotTargetingState.IllegalDimmed;
            }

            if (_slotHighlightImage != null)
            {
                if (_targetingState == SlotTargetingState.LegalTarget)
                {
                    _slotHighlightImage.enabled = true;
                    _slotHighlightImage.color = _legalTargetHighlightColor.a > 0.01f ? _legalTargetHighlightColor : DefaultLegalTargetHighlightColor;
                }
                else if (isSelected)
                {
                    _slotHighlightImage.enabled = true;
                    _slotHighlightImage.color = _selectedHighlightColor.a > 0.01f ? _selectedHighlightColor : DefaultSelectedHighlightColor;
                }
                else
                {
                    _slotHighlightImage.enabled = false;
                }
            }
        }

        private void HandleSlotClicked()
        {
            _onSlotClicked?.Invoke(_ownerPlayerId, _slotIndex, _occupantInstanceId);
        }

        private void HandleCardClicked(int clickedInstanceId)
        {
            _onSlotClicked?.Invoke(_ownerPlayerId, _slotIndex, clickedInstanceId);
        }
    }
}
