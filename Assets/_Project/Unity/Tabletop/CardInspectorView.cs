using System.Globalization;
using System.Text;
using Aethercrown.Core.Cards;
using UnityEngine;
using UnityEngine.UI;

namespace Aethercrown.Unity.Tabletop
{
    /// <summary>
    /// Presentation-only side panel displaying detailed Base and Evolved card information
    /// when hovering or inspecting any card on the tabletop, mulligan, or pack reveal screen.
    /// </summary>
    public sealed class CardInspectorView : MonoBehaviour
    {
        [Header("Inspector Layout")]
        [SerializeField] private GameObject _contentRoot = null;
        [SerializeField] private Image _portraitPreview = null;
        [SerializeField] private Image _factionAccentBar = null;
        [SerializeField] private Text _titleText = null;
        [SerializeField] private Text _metaText = null;
        [SerializeField] private Text _baseStatsAndRulesText = null;
        [SerializeField] private Text _evoStatsAndRulesText = null;

        private CardData _inspectedCard;
        private bool _inspectedEvolved;

        /// <summary>Gets the card currently displayed in the inspector, or null when idle.</summary>
        public CardData InspectedCard => _inspectedCard;

        /// <summary>Gets whether the inspected card preview is showing Evolved art.</summary>
        public bool InspectedEvolved => _inspectedEvolved;

        /// <summary>Populates the read-only inspector with Base and Evolved details for <paramref name="card"/>.</summary>
        public void ShowCard(CardData card, bool isEvolved = false)
        {
            _inspectedCard = card;
            _inspectedEvolved = isEvolved;

            if (card == null)
            {
                Clear();
                return;
            }

            if (_contentRoot != null)
            {
                _contentRoot.SetActive(true);
            }

            if (_portraitPreview != null)
            {
                Sprite sprite = CardVisualController.LoadCardSpriteWithEvoFallback(card, isEvolved);
                if (sprite != null)
                {
                    _portraitPreview.sprite = sprite;
                    _portraitPreview.color = Color.white;
                }
                else
                {
                    _portraitPreview.sprite = null;
                    _portraitPreview.color = CardVisualController.GetFactionPlaceholderColor(card.Faction, isEvolved);
                }
            }

            if (_factionAccentBar != null)
            {
                _factionAccentBar.color = CardVisualController.GetFactionFrameTrimColor(
                    card.Faction,
                    new Color(0.58f, 0.54f, 0.48f, 1f));
            }

            if (_titleText != null)
            {
                _titleText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}  [{1} Mana]{2}",
                    card.CardName,
                    card.ManaCost,
                    isEvolved ? " (ASCENDED)" : string.Empty);
            }

            if (_metaText != null)
            {
                _metaText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} • {1} • {2}{3}",
                    card.Faction,
                    card.Rarity,
                    card.CardType,
                    card.SubFaction != SubFaction.Universal ? " • " + card.SubFaction : string.Empty);
            }

            if (_baseStatsAndRulesText != null)
            {
                _baseStatsAndRulesText.text = FormatStateBlock("BASE", card, evolved: false);
            }

            if (_evoStatsAndRulesText != null)
            {
                _evoStatsAndRulesText.text = card.CanEvolve
                    ? FormatStateBlock("EVOLVED", card, evolved: true)
                    : "EVOLVED: Cannot Evolve";
            }
        }

        /// <summary>Resets the inspector to its idle placeholder state.</summary>
        public void Clear()
        {
            _inspectedCard = null;
            _inspectedEvolved = false;

            if (_titleText != null)
            {
                _titleText.text = "Card Inspector";
            }

            if (_metaText != null)
            {
                _metaText.text = "Hover any card to inspect Base & Evolved states.";
            }

            if (_baseStatsAndRulesText != null)
            {
                _baseStatsAndRulesText.text = string.Empty;
            }

            if (_evoStatsAndRulesText != null)
            {
                _evoStatsAndRulesText.text = string.Empty;
            }
        }

        private static string FormatStateBlock(string label, CardData card, bool evolved)
        {
            CardStateData state = card.GetState(evolved);
            var sb = new StringBuilder(128);
            sb.Append(label);

            if (card.CardType == CardType.Unit)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, " ({0}/{1})", state.Attack, state.Health);
            }
            else if (card.CardType == CardType.Relic && !evolved)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, " (Countdown {0})", state.Health);
            }

            if (state.Keywords.Count > 0)
            {
                sb.Append(" [");
                for (int i = 0; i < state.Keywords.Count; i++)
                {
                    if (i > 0)
                    {
                        sb.Append(", ");
                    }

                    sb.Append(state.Keywords[i]);
                }

                sb.Append(']');
            }

            sb.Append('\n');
            sb.Append(string.IsNullOrEmpty(state.CardText) ? "No additional rules text." : state.CardText);
            return sb.ToString();
        }
    }
}
