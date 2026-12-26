using System.Globalization;
using Aethercrown.Core.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace Aethercrown.Unity.Tabletop
{
    /// <summary>
    /// Presentation-only Mana readout cluster for either player (Docs/CARD_FRAME_AND_HUD_SPEC.md §3).
    /// Renders a fixed-position gem row up to 10 (filled = current, hollow = spent, ghost = future max)
    /// alongside a "current/max" numeral bound strictly to <see cref="PlayerState.CurrentMana"/> and
    /// <see cref="PlayerState.MaxMana"/>. Never mutates Core state.
    /// </summary>
    public sealed class ManaGemClusterView : MonoBehaviour
    {
        [Header("Mana Gem Row (0..9) & Numeral")]
        [SerializeField] private Image[] _manaGems = new Image[PlayerState.HardMaxMana];
        [SerializeField] private Text _numeralText = null;

        [Header("Gem State Palette")]
        [SerializeField] private Color _filledGemColor = new Color(0.28f, 0.72f, 1.00f, 1.00f);
        [SerializeField] private Color _hollowSpentGemColor = new Color(0.20f, 0.30f, 0.44f, 0.55f);
        [SerializeField] private Color _ghostFutureGemColor = new Color(0.14f, 0.16f, 0.22f, 0.20f);

        private int _displayedCurrentMana;
        private int _displayedMaxMana;
        private int _filledGemCount;
        private int _hollowGemCount;
        private int _ghostGemCount;

        /// <summary>Gets the last bound CurrentMana value.</summary>
        public int DisplayedCurrentMana => _displayedCurrentMana;

        /// <summary>Gets the last bound MaxMana value.</summary>
        public int DisplayedMaxMana => _displayedMaxMana;

        /// <summary>Gets the count of filled (available) gems rendered.</summary>
        public int FilledGemCount => _filledGemCount;

        /// <summary>Gets the count of hollow (spent this turn) gems rendered.</summary>
        public int HollowGemCount => _hollowGemCount;

        /// <summary>Gets the count of ghost (future max) gems rendered.</summary>
        public int GhostGemCount => _ghostGemCount;

        /// <summary>Gets the exact formatted numeral text currently displayed ("current/max").</summary>
        public string DisplayedNumeralText => _numeralText != null ? _numeralText.text : string.Empty;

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
                    gem.color = _filledGemColor;
                }
                else if (i < clampedMax)
                {
                    gem.color = _hollowSpentGemColor;
                }
                else
                {
                    gem.color = _ghostFutureGemColor;
                }
            }
        }
    }
}
