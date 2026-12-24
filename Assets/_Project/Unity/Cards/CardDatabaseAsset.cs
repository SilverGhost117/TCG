using System;
using System.Collections.Generic;
using Aethercrown.Core.Cards;
using UnityEngine;

namespace Aethercrown.Unity.Cards
{
    /// <summary>
    /// Unity ScriptableObject catalog referencing all imported <see cref="CardDefinitionAsset"/> assets.
    /// Builds an immutable <see cref="CardDatabase"/> for the Core simulation at runtime.
    /// </summary>
    [CreateAssetMenu(fileName = "CardDatabase", menuName = "Aethercrown/Cards/Card Database Asset")]
    public sealed class CardDatabaseAsset : ScriptableObject
    {
        [SerializeField] private List<CardDefinitionAsset> _cards = new List<CardDefinitionAsset>();

        /// <summary>Gets the read-only list of serialized card definition assets.</summary>
        public IReadOnlyList<CardDefinitionAsset> Cards => _cards;

        /// <summary>
        /// Replaces the referenced card definition list (invoked by the Editor CSV importer).
        /// </summary>
        public void SetCards(IReadOnlyList<CardDefinitionAsset> cards)
        {
            if (cards == null)
            {
                throw new ArgumentNullException(nameof(cards));
            }

            _cards = new List<CardDefinitionAsset>(cards.Count);
            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i] != null)
                {
                    _cards.Add(cards[i]);
                }
            }
        }

        /// <summary>
        /// Constructs an immutable Core <see cref="CardDatabase"/> from all serialized card assets.
        /// </summary>
        public CardDatabase BuildRuntimeDatabase()
        {
            var coreCards = new List<CardData>(_cards != null ? _cards.Count : 0);
            if (_cards != null)
            {
                for (int i = 0; i < _cards.Count; i++)
                {
                    CardDefinitionAsset asset = _cards[i];
                    if (asset != null)
                    {
                        coreCards.Add(asset.ToCardData());
                    }
                }
            }

            return new CardDatabase(coreCards);
        }
    }
}
