using System;
using System.Globalization;
using Aethercrown.Core.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace Aethercrown.Unity.Tabletop
{
    /// <summary>
    /// Presentation-only right-rail resource cluster (Deck / Graveyard / Soul) for either player
    /// (Docs/CARD_FRAME_AND_HUD_SPEC.md §3).
    /// Soul count is always visible for both players (Soulcraft is public information) and pulses
    /// when a SpendSoul gate in hand becomes affordable.
    /// </summary>
    public sealed class ResourceRailClusterView : MonoBehaviour
    {
        private static readonly Color DefaultSoulBaseColor = new Color(0.282f, 0.878f, 0.745f, 1.00f);
        private static readonly Color DefaultSoulPulseBrightColor = new Color(0.62f, 1.00f, 0.90f, 1.00f);

        [Header("Resource Readouts")]
        [SerializeField] private Text _deckCountText = null;
        [SerializeField] private Text _graveyardCountText = null;
        [SerializeField] private Button _graveyardInspectButton = null;
        [SerializeField] private Text _soulCountText = null;
        [SerializeField] private Image _soulFlameIcon = null;
        [SerializeField] private Image _soulPulseGlow = null;

        [Header("Soul Palette")]
        [SerializeField] private Color _soulBaseColor = new Color(0.282f, 0.878f, 0.745f, 1.00f);
        [SerializeField] private Color _soulPulseBrightColor = new Color(0.62f, 1.00f, 0.90f, 1.00f);

        private int _ownerPlayerId;
        private int _displayedDeckCount;
        private int _displayedGraveyardCount;
        private int _displayedSoulCount;
        private bool _isSoulPulseActive;
        private bool _reducedMotion;
        private Action<int> _onGraveyardInspectRequested;

        /// <summary>Gets the player seat (0 or 1) represented by this resource stack.</summary>
        public int OwnerPlayerId => _ownerPlayerId;

        /// <summary>Gets the last bound Deck count.</summary>
        public int DisplayedDeckCount => _displayedDeckCount;

        /// <summary>Gets the last bound Graveyard count.</summary>
        public int DisplayedGraveyardCount => _displayedGraveyardCount;

        /// <summary>Gets the last bound Soul count.</summary>
        public int DisplayedSoulCount => _displayedSoulCount;

        /// <summary>Gets whether the Soul indicator is actively pulsing because a SpendSoul gate in hand is affordable.</summary>
        public bool IsSoulPulseActive => _isSoulPulseActive;

        private void Awake()
        {
            if (_graveyardInspectButton != null)
            {
                _graveyardInspectButton.onClick.AddListener(HandleGraveyardClicked);
            }
        }

        private void OnDestroy()
        {
            if (_graveyardInspectButton != null)
            {
                _graveyardInspectButton.onClick.RemoveListener(HandleGraveyardClicked);
            }
        }

        private void Update()
        {
            if (!_isSoulPulseActive || _soulPulseGlow == null)
            {
                return;
            }

            Color pulseColor = _soulPulseBrightColor.a > 0.01f ? _soulPulseBrightColor : DefaultSoulPulseBrightColor;
            float alpha;
            if (_reducedMotion)
            {
                alpha = 0.55f;
            }
            else
            {
                float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * (2f * Mathf.PI / 1.6f));
                alpha = Mathf.Lerp(0.32f, 0.85f, wave);
            }

            _soulPulseGlow.color = new Color(pulseColor.r, pulseColor.g, pulseColor.b, alpha);
        }

        /// <summary>
        /// Wires the seat index and optional Graveyard inspection click callback.
        /// </summary>
        public void Initialize(int ownerPlayerId, Action<int> onGraveyardInspectRequested = null)
        {
            _ownerPlayerId = ownerPlayerId;
            _onGraveyardInspectRequested = onGraveyardInspectRequested;
        }

        /// <summary>
        /// Refreshes Deck, Graveyard, and Soul counts strictly from a read-only <see cref="PlayerState"/> snapshot.
        /// </summary>
        public void Refresh(PlayerState player, bool hasAffordableSpendSoulInHand, bool reducedMotion = false)
        {
            if (player == null)
            {
                return;
            }

            _ownerPlayerId = player.PlayerId;
            _displayedDeckCount = player.Deck.Count;
            _displayedGraveyardCount = player.Graveyard.Count;
            _displayedSoulCount = player.SoulCount;
            _isSoulPulseActive = hasAffordableSpendSoulInHand;
            _reducedMotion = reducedMotion;

            Color baseColor = _soulBaseColor.a > 0.01f ? _soulBaseColor : DefaultSoulBaseColor;
            Color pulseColor = _soulPulseBrightColor.a > 0.01f ? _soulPulseBrightColor : DefaultSoulPulseBrightColor;

            if (_deckCountText != null)
            {
                _deckCountText.text = "Deck " + _displayedDeckCount.ToString(CultureInfo.InvariantCulture);
            }

            if (_graveyardCountText != null)
            {
                _graveyardCountText.text = "GY " + _displayedGraveyardCount.ToString(CultureInfo.InvariantCulture);
            }

            if (_soulCountText != null)
            {
                _soulCountText.text = "Soul " + _displayedSoulCount.ToString(CultureInfo.InvariantCulture);
                _soulCountText.color = _isSoulPulseActive ? pulseColor : baseColor;
            }

            if (_soulFlameIcon != null)
            {
                _soulFlameIcon.color = _isSoulPulseActive ? pulseColor : baseColor;
            }

            if (_soulPulseGlow != null)
            {
                _soulPulseGlow.gameObject.SetActive(_isSoulPulseActive);
                if (_isSoulPulseActive)
                {
                    _soulPulseGlow.color = new Color(pulseColor.r, pulseColor.g, pulseColor.b, 0.55f);
                }
            }
        }

        private void HandleGraveyardClicked()
        {
            _onGraveyardInspectRequested?.Invoke(_ownerPlayerId);
        }
    }
}
