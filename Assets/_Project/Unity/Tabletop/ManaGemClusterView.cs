using System.Globalization;
using Aethercrown.Core.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace Aethercrown.Unity.Tabletop
{
    /// <summary>
    /// Presentation-only Mana readout cluster for either player (Docs/CARD_FRAME_AND_HUD_SPEC.md §3).
    /// Renders a fixed-position gem row up to 10 (lit = current, hollow = spent up to max, ghost = future max)
    /// alongside a "current/max" numeral bound strictly to <see cref="PlayerState.CurrentMana"/> and
    /// <see cref="PlayerState.MaxMana"/>. Guards against zero-alpha deserialized colors and self-heals
    /// child references if needed. Never mutates Core state.
    /// </summary>
    public sealed class ManaGemClusterView : MonoBehaviour
    {
        private static readonly Color DefaultFilledGemColor = new Color(0.28f, 0.78f, 1.00f, 1.00f);
        private static readonly Color DefaultHollowSpentGemColor = new Color(0.22f, 0.34f, 0.50f, 0.80f);
        private static readonly Color DefaultGhostFutureGemColor = new Color(0.14f, 0.17f, 0.24f, 0.22f);

        [Header("Mana Gem Row (0..9) & Numeral")]
        [SerializeField] private Image[] _manaGems = new Image[PlayerState.HardMaxMana];
        [SerializeField] private Text _numeralText = null;

        [Header("Gem State Palette")]
        [SerializeField] private Color _filledGemColor = new Color(0.28f, 0.78f, 1.00f, 1.00f);
        [SerializeField] private Color _hollowSpentGemColor = new Color(0.22f, 0.34f, 0.50f, 0.80f);
        [SerializeField] private Color _ghostFutureGemColor = new Color(0.14f, 0.17f, 0.24f, 0.22f);

        private int _displayedCurrentMana;
        private int _displayedMaxMana;
        private int _filledGemCount;
        private int _hollowGemCount;
        private int _ghostGemCount;

        /// <summary>Gets the last bound CurrentMana value.</summary>
        public int DisplayedCurrentMana => _displayedCurrentMana;

        /// <summary>Gets the last bound MaxMana value.</summary>
        public int DisplayedMaxMana => _displayedMaxMana;

        /// <summary>Gets the count of lit/filled (available) gems rendered.</summary>
        public int FilledGemCount => _filledGemCount;

        /// <summary>Gets the count of hollow (spent this turn) gems rendered.</summary>
        public int HollowGemCount => _hollowGemCount;

        /// <summary>Gets the count of ghost (future max) gems rendered.</summary>
        public int GhostGemCount => _ghostGemCount;

        /// <summary>Gets the exact formatted numeral text currently displayed ("current/max").</summary>
        public string DisplayedNumeralText => _numeralText != null ? _numeralText.text : string.Empty;

        private void Awake()
        {
            EnsureBindings();
        }

        /// <summary>
        /// Refreshes the gem row and numeral strictly from a read-only <see cref="PlayerState"/> snapshot.
        /// </summary>
        public void Refresh(PlayerState player)
        {
            if (player == null)
            {
                Refresh(0, 0);
                return;
            }

            Refresh(player.CurrentMana, player.MaxMana);
        }

        /// <summary>
        /// Refreshes the gem row and numeral from explicit CurrentMana / MaxMana counts.
        /// </summary>
        public void Refresh(int currentMana, int maxMana)
        {
            EnsureBindings();

            int clampedMax = maxMana < 0 ? 0 : (maxMana > PlayerState.HardMaxMana ? PlayerState.HardMaxMana : maxMana);
            int clampedCurrent = currentMana < 0 ? 0 : (currentMana > PlayerState.HardMaxMana ? PlayerState.HardMaxMana : currentMana);

            _displayedCurrentMana = clampedCurrent;
            _displayedMaxMana = clampedMax;
            _filledGemCount = clampedCurrent;
            _hollowGemCount = clampedMax > clampedCurrent ? clampedMax - clampedCurrent : 0;
            _ghostGemCount = PlayerState.HardMaxMana - (clampedMax > clampedCurrent ? clampedMax : clampedCurrent);

            if (_numeralText != null)
            {
                _numeralText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}/{1}",
                    clampedCurrent,
                    clampedMax);
            }

            if (_manaGems == null)
            {
                return;
            }

            Color litColor = _filledGemColor.a > 0.01f ? _filledGemColor : DefaultFilledGemColor;
            Color hollowColor = _hollowSpentGemColor.a > 0.01f ? _hollowSpentGemColor : DefaultHollowSpentGemColor;
            Color ghostColor = _ghostFutureGemColor.a > 0.01f ? _ghostFutureGemColor : DefaultGhostFutureGemColor;

            for (int i = 0; i < _manaGems.Length && i < PlayerState.HardMaxMana; i++)
            {
                Image gem = _manaGems[i];
                if (gem == null)
                {
                    continue;
                }

                gem.gameObject.SetActive(true);
                if (i < clampedCurrent)
                {
                    gem.color = litColor;
                    gem.transform.localScale = new Vector3(1.06f, 1.06f, 1f);
                }
                else if (i < clampedMax)
                {
                    gem.color = hollowColor;
                    gem.transform.localScale = Vector3.one;
                }
                else
                {
                    gem.color = ghostColor;
                    gem.transform.localScale = new Vector3(0.86f, 0.86f, 1f);
                }
            }
        }

        private void EnsureBindings()
        {
            if (_numeralText == null)
            {
                Text[] texts = GetComponentsInChildren<Text>(true);
                for (int i = 0; i < texts.Length; i++)
                {
                    if (texts[i] != null)
                    {
                        _numeralText = texts[i];
                        break;
                    }
                }
            }

            bool needsGems = _manaGems == null || _manaGems.Length < PlayerState.HardMaxMana;
            if (!needsGems)
            {
                for (int i = 0; i < PlayerState.HardMaxMana; i++)
                {
                    if (_manaGems[i] == null)
                    {
                        needsGems = true;
                        break;
                    }
                }
            }

            if (needsGems)
            {
                Image[] images = GetComponentsInChildren<Image>(true);
                var found = new Image[PlayerState.HardMaxMana];
                int count = 0;
                for (int i = 0; i < images.Length && count < PlayerState.HardMaxMana; i++)
                {
                    Image img = images[i];
                    if (img != null && img.gameObject != gameObject &&
                        img.gameObject.name != null && img.gameObject.name.IndexOf("Gem", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        found[count++] = img;
                    }
                }

                if (count > 0)
                {
                    _manaGems = found;
                }
            }
        }
    }
}
