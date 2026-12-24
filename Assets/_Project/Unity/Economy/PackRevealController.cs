using System;
using System.Collections.Generic;
using System.Globalization;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Simulation;
using Aethercrown.Unity.Tabletop;
using UnityEngine;
using UnityEngine.UI;

namespace Aethercrown.Unity.Economy
{
    /// <summary>
    /// Wires <see cref="PackOpeningResult"/> pulls to PF_CardView.prefab (<see cref="CardVisualController"/>)
    /// so Epic and Legendary pulls trigger holographic foil shimmer, sparkle, and aura reveal hooks,
    /// while updating the read-only <see cref="PackOddsDisclosureView"/>.
    /// </summary>
    public sealed class PackRevealController : MonoBehaviour
    {
        [Header("Card Reveal Prefab & Anchors")]
        [SerializeField] private CardVisualController _cardViewPrefab = null;
        [SerializeField] private RectTransform[] _cardRevealSlots = new RectTransform[PackEconomyConfig.DefaultCardsPerPack];
        [SerializeField] private RectTransform _fallbackContainer = null;

        [Header("Summary & Compliance Views")]
        [SerializeField] private Text _revealSummaryText = null;
        [SerializeField] private PackOddsDisclosureView _oddsDisclosureView = null;

        private readonly List<CardVisualController> _spawnedViews = new List<CardVisualController>(PackEconomyConfig.DefaultCardsPerPack);

        /// <summary>Gets the active spawned card view instances from the latest pack reveal.</summary>
        public IReadOnlyList<CardVisualController> SpawnedViews => _spawnedViews;

        /// <summary>Raised when an Epic card is revealed (for SFX/VFX hooks).</summary>
        public event Action<PackCardPull, CardVisualController> OnEpicPullRevealed;

        /// <summary>Raised when a Legendary card is revealed (for SFX/VFX/camera-shake hooks).</summary>
        public event Action<PackCardPull, CardVisualController> OnLegendaryPullRevealed;

        /// <summary>Raised after all 5 cards in the pack have been bound and revealed.</summary>
        public event Action<PackOpeningResult> OnPackRevealCompleted;

        /// <summary>
        /// Clears prior card views, binds all 5 pulled cards to PF_CardView instances via
        /// <see cref="CardVisualController"/>, triggers Epic/Legendary foil &amp; aura reveals,
        /// and refreshes the odds/pity disclosure panel.
        /// </summary>
        public void DisplayPackResult(
            PackOpeningResult result,
            PlayerCollectionState account = null,
            string aiArtDisclosureNote = null)
        {
            if (result == null)
            {
                throw new ArgumentNullException(nameof(result));
            }

            ClearSpawnedViews();

            if (!result.IsSuccess)
            {
                if (_revealSummaryText != null)
                {
                    _revealSummaryText.text = "Pack open failed: " + result.ErrorReason;
                }

                return;
            }

            int epicCount = 0;
            int legendaryCount = 0;

            for (int i = 0; i < result.Pulls.Count; i++)
            {
                PackCardPull pull = result.Pulls[i];
                CardVisualController view = SpawnViewForSlot(i);
                if (view != null)
                {
                    CardData card = pull.Card;
                    KeywordMask baseKeywords = KeywordMaskHelper.FromKeywordList(card.BaseKeywords);
                    view.Bind(
                        card,
                        instanceId: -(i + 1),
                        isEvolved: false,
                        currentManaCost: card.ManaCost,
                        currentAttack: card.BaseAttack,
                        currentHealth: card.BaseHealth,
                        activeKeywords: baseKeywords,
                        onCardClicked: null);

                    if (card.Rarity == Rarity.Epic)
                    {
                        epicCount++;
                        view.PlayPackPullReveal(Rarity.Epic);
                        OnEpicPullRevealed?.Invoke(pull, view);
                    }
                    else if (card.Rarity == Rarity.Legendary)
                    {
                        legendaryCount++;
                        view.PlayPackPullReveal(Rarity.Legendary);
                        view.SetSelected(true);
                        OnLegendaryPullRevealed?.Invoke(pull, view);
                    }

                    _spawnedViews.Add(view);
                }
                else
                {
                    if (pull.Card.Rarity == Rarity.Epic)
                    {
                        epicCount++;
                        OnEpicPullRevealed?.Invoke(pull, null);
                    }
                    else if (pull.Card.Rarity == Rarity.Legendary)
                    {
                        legendaryCount++;
                        OnLegendaryPullRevealed?.Invoke(pull, null);
                    }
                }
            }

            if (_revealSummaryText != null)
            {
                string pityTag = result.LegendaryPityTriggered
                    ? " [LEGENDARY PITY]"
                    : (result.EpicPityTriggered ? " [EPIC PITY]" : string.Empty);

                _revealSummaryText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Opened {0} cards (Epics: {1}, Legendaries: {2}) | Auto-Dust: +{3}{4}",
                    result.Pulls.Count,
                    epicCount,
                    legendaryCount,
                    result.TotalDustGranted,
                    pityTag);
            }

            if (_oddsDisclosureView != null && account != null)
            {
                _oddsDisclosureView.Refresh(account, aiArtDisclosureNote);
            }

            OnPackRevealCompleted?.Invoke(result);
        }

        /// <summary>Destroys any previously spawned card reveal views.</summary>
        public void ClearSpawnedViews()
        {
            for (int i = 0; i < _spawnedViews.Count; i++)
            {
                if (_spawnedViews[i] != null)
                {
                    Destroy(_spawnedViews[i].gameObject);
                }
            }

            _spawnedViews.Clear();
        }

        private CardVisualController SpawnViewForSlot(int slotIndex)
        {
            if (_cardViewPrefab == null)
            {
                return null;
            }

            Transform parent = _fallbackContainer != null ? _fallbackContainer : transform;
            if (_cardRevealSlots != null && slotIndex >= 0 && slotIndex < _cardRevealSlots.Length && _cardRevealSlots[slotIndex] != null)
            {
                parent = _cardRevealSlots[slotIndex];
            }

            return Instantiate(_cardViewPrefab, parent, false);
        }
    }
}
