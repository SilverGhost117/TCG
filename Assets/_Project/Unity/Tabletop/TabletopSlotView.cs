using System;
using Aethercrown.Core.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace Aethercrown.Unity.Tabletop
{
    /// <summary>
    /// Presentation-only view for one of the 5 battlefield slots (Slot 0..4) per player.
    /// Hosts an instantiated PF_CardView when occupied and forwards click intent to <see cref="MatchTabletopController"/>.
    /// </summary>
    public sealed class TabletopSlotView : MonoBehaviour
    {
        [SerializeField] private int _ownerPlayerId = 0;
        [SerializeField] private int _slotIndex = 0;
        [SerializeField] private RectTransform _cardAnchor = null;
        [SerializeField] private Image _slotHighlightImage = null;
        [SerializeField] private Button _slotButton = null;

        private CardVisualController _occupantView;
        private int _occupantInstanceId = PlayerAction.NoTarget;
        private Action<int, int, int> _onSlotClicked;
        private Action<Aethercrown.Core.Cards.CardData, bool> _onCardHovered;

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

        /// <summary>
        /// Initializes callback wiring for this tabletop slot.
        /// </summary>
        public void Initialize(
            int ownerPlayerId,
            int slotIndex,
            Action<int, int, int> onSlotClicked,
            Action<Aethercrown.Core.Cards.CardData, bool> onCardHovered = null)
        {
            _ownerPlayerId = ownerPlayerId;
            _slotIndex = slotIndex;
            _onSlotClicked = onSlotClicked;
            _onCardHovered = onCardHovered;
        }

        /// <summary>
        /// Updates the displayed occupant card from a read-only <see cref="CardInstance"/> snapshot.
        /// </summary>
        public void RefreshOccupant(CardInstance occupant, CardVisualController cardViewPrefab, bool isSelected)
        {
            if (occupant == null)
            {
                _occupantInstanceId = PlayerAction.NoTarget;
                if (_occupantView != null)
                {
                    Destroy(_occupantView.gameObject);
                    _occupantView = null;
                }

                SetHighlight(false);
                return;
            }

            _occupantInstanceId = occupant.InstanceId;

            if (_occupantView == null && cardViewPrefab != null)
            {
                Transform parent = _cardAnchor != null ? _cardAnchor : transform;
                _occupantView = Instantiate(cardViewPrefab, parent, false);
            }

            if (_occupantView != null)
            {
                _occupantView.Bind(occupant, HandleCardClicked, _onCardHovered);
                _occupantView.SetSelected(isSelected);
            }

            SetHighlight(isSelected);
        }

        /// <summary>
        /// Toggles visual highlight border on this slot.
        /// </summary>
        public void SetHighlight(bool highlighted)
        {
            if (_slotHighlightImage != null)
            {
                _slotHighlightImage.enabled = highlighted;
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
