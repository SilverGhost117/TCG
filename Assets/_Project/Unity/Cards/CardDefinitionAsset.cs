using System;
using Aethercrown.Core.Cards;
using UnityEngine;

namespace Aethercrown.Unity.Cards
{
    /// <summary>
    /// Unity ScriptableObject mirror of <see cref="CardData"/> generated from Docs/CARD_DATABASE.csv
    /// for Inspector preview and Unity asset references. Never hand-edit; regenerate via the CSV importer.
    /// </summary>
    [CreateAssetMenu(fileName = "CardDefinition", menuName = "Aethercrown/Cards/Card Definition Asset")]
    public sealed class CardDefinitionAsset : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private string _cardId = string.Empty;
        [SerializeField] private string _cardName = string.Empty;
        [SerializeField] private Faction _faction;
        [SerializeField] private SubFaction _subFaction;
        [SerializeField] private CardType _cardType;
        [SerializeField] private Rarity _rarity;
        [SerializeField] private bool _isToken;
        [SerializeField] private int _manaCost;

        [Header("Base State")]
        [SerializeField] private SerializableCardState _baseState = new SerializableCardState();

        [Header("Evolved State (Units Only)")]
        [SerializeField] private SerializableCardState _evolvedState = new SerializableCardState();

        [Header("Art")]
        [TextArea(2, 4)]
        [SerializeField] private string _artPromptTag = string.Empty;
        [SerializeField] private string _artAssetPath = string.Empty;

        /// <summary>Gets the immutable CardId key.</summary>
        public string CardId => _cardId;

        /// <summary>Gets the display card name.</summary>
        public string CardName => _cardName;

        /// <summary>Gets the art asset key for Base art.</summary>
        public string ArtAssetPath => _artAssetPath;

        /// <summary>Gets the derived art asset key for Evolved art (&lt;ArtAssetPath&gt;_evo).</summary>
        public string EvolvedArtAssetPath => string.IsNullOrEmpty(_artAssetPath) ? string.Empty : _artAssetPath + "_evo";

        /// <summary>
        /// Copies all fields from a validated Core <see cref="CardData"/> blueprint into this ScriptableObject.
        /// </summary>
        public void PopulateFrom(CardData cardData)
        {
            if (cardData == null)
            {
                throw new ArgumentNullException(nameof(cardData));
            }

            _cardId = cardData.CardId;
            _cardName = cardData.CardName;
            _faction = cardData.Faction;
            _subFaction = cardData.SubFaction;
            _cardType = cardData.CardType;
            _rarity = cardData.Rarity;
            _isToken = cardData.IsToken;
            _manaCost = cardData.ManaCost;

            if (_baseState == null)
            {
                _baseState = new SerializableCardState();
            }

            if (_evolvedState == null)
            {
                _evolvedState = new SerializableCardState();
            }

            _baseState.PopulateFrom(cardData.BaseState);
            _evolvedState.PopulateFrom(cardData.EvolvedState);

            _artPromptTag = cardData.ArtPromptTag;
            _artAssetPath = cardData.ArtAssetPath;
        }

        /// <summary>
        /// Converts this ScriptableObject mirror back into an immutable Core <see cref="CardData"/> instance.
        /// </summary>
        public CardData ToCardData()
        {
            CardStateData baseState = _baseState != null ? _baseState.ToCore() : CardStateData.Empty;
            CardStateData evolvedState = _cardType == CardType.Unit
                ? (_evolvedState != null ? _evolvedState.ToCore() : CardStateData.Empty)
                : CardStateData.Empty;

            return new CardData(
                _cardId,
                _cardName,
                _faction,
                _subFaction,
                _cardType,
                _rarity,
                _isToken,
                _manaCost,
                baseState,
                evolvedState,
                _artPromptTag,
                _artAssetPath);
        }
    }
}
