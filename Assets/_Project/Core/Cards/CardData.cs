using System;
using System.Collections.Generic;
using Aethercrown.Core.Import;

namespace Aethercrown.Core.Cards
{
    /// <summary>
    /// Immutable static blueprint of a card loaded from Docs/CARD_DATABASE.csv (GDD Section 7.2 &amp; 7.3).
    /// Supports both Base and Evolved states for Units, and single Base state for Spells and Relics.
    /// </summary>
    public sealed class CardData
    {
        private readonly KeywordEntry[] _effectiveEvolvedKeywords;

        /// <summary>Gets the unique immutable primary key (e.g. SOL_001, SOL_T01).</summary>
        public string CardId { get; }

        /// <summary>Gets the display title (max 28 characters).</summary>
        public string CardName { get; }

        /// <summary>Gets the owning faction or Neutral.</summary>
        public Faction Faction { get; }

        /// <summary>Gets the sub-faction archetype or Universal.</summary>
        public SubFaction SubFaction { get; }

        /// <summary>Gets the card type (Unit, Spell, or Relic).</summary>
        public CardType CardType { get; }

        /// <summary>Gets the rarity tier.</summary>
        public Rarity Rarity { get; }

        /// <summary>Gets whether this card is an uncollectible token that cannot be placed in decks.</summary>
        public bool IsToken { get; }

        /// <summary>Gets whether this card is collectible and eligible for deck construction.</summary>
        public bool IsCollectible => !IsToken;

        /// <summary>Gets the printed Mana cost (0 to 10).</summary>
        public int ManaCost { get; }

        /// <summary>Gets the immutable Base state definition.</summary>
        public CardStateData BaseState { get; }

        /// <summary>Gets the immutable Evolved state definition (CardStateData.Empty for non-Unit cards).</summary>
        public CardStateData EvolvedState { get; }

        /// <summary>Gets whether this card can evolve (true for Units only).</summary>
        public bool CanEvolve => CardType == CardType.Unit;

        /// <summary>Gets the Base Attack value.</summary>
        public int BaseAttack => BaseState.Attack;

        /// <summary>Gets the Base Health (or Relic Countdown) value.</summary>
        public int BaseHealth => BaseState.Health;

        /// <summary>Gets the Base state keywords.</summary>
        public IReadOnlyList<KeywordEntry> BaseKeywords => BaseState.Keywords;

        /// <summary>Gets the Base state DSL effect scripts.</summary>
        public IReadOnlyList<string> BaseEffectScripts => BaseState.EffectScripts;

        /// <summary>Gets the Base state rules text.</summary>
        public string BaseCardText => BaseState.CardText;

        /// <summary>Gets the absolute Evolved Attack value (0 for Spells and Relics).</summary>
        public int EvoAttack => EvolvedState.Attack;

        /// <summary>Gets the absolute Evolved Health value (0 for Spells and Relics).</summary>
        public int EvoHealth => EvolvedState.Health;

        /// <summary>Gets the authored Evolved state keywords (without synthetic Rush injection).</summary>
        public IReadOnlyList<KeywordEntry> EvoKeywords => EvolvedState.Keywords;

        /// <summary>Gets the Evolved state DSL effect scripts.</summary>
        public IReadOnlyList<string> EvoEffectScripts => EvolvedState.EffectScripts;

        /// <summary>Gets the Evolved state rules text.</summary>
        public string EvoCardText => EvolvedState.CardText;

        /// <summary>Gets the Attack delta applied on Evolution (EvoAttack - BaseAttack; 0 for non-Units).</summary>
        public int EvoAttackDelta => CanEvolve ? EvolvedState.Attack - BaseState.Attack : 0;

        /// <summary>Gets the Health delta applied on Evolution (EvoHealth - BaseHealth; 0 for non-Units).</summary>
        public int EvoHealthDelta => CanEvolve ? EvolvedState.Health - BaseState.Health : 0;

        /// <summary>Gets the effective keywords active when this Unit is Evolved (authored EvoKeywords plus engine-granted Rush per GDD Section 4.3).</summary>
        public IReadOnlyList<KeywordEntry> EffectiveEvolvedKeywords { get; }

        /// <summary>Gets the concise visual descriptor fed into the Art Style Guide prompt template.</summary>
        public string ArtPromptTag { get; }

        /// <summary>Gets the Unity resource/addressable key for Base card art (e.g. Art/Cards/SOL_001).</summary>
        public string ArtAssetPath { get; }

        /// <summary>Gets the derived Evolved card art key (&lt;ArtAssetPath&gt;_evo).</summary>
        public string EvolvedArtAssetPath => string.IsNullOrEmpty(ArtAssetPath) ? string.Empty : ArtAssetPath + "_evo";

        /// <summary>
        /// Initializes a new immutable <see cref="CardData"/> blueprint.
        /// </summary>
        public CardData(
            string cardId,
            string cardName,
            Faction faction,
            SubFaction subFaction,
            CardType cardType,
            Rarity rarity,
            bool isToken,
            int manaCost,
            CardStateData baseState,
            CardStateData evolvedState,
            string artPromptTag,
            string artAssetPath)
        {
            if (string.IsNullOrWhiteSpace(cardId))
            {
                throw new ArgumentException("CardId cannot be null or whitespace.", nameof(cardId));
            }

            if (string.IsNullOrWhiteSpace(cardName))
            {
                throw new ArgumentException("CardName cannot be null or whitespace.", nameof(cardName));
            }

            if (!Enum.IsDefined(typeof(Faction), faction))
            {
                throw new ArgumentOutOfRangeException(nameof(faction), faction, "Undefined Faction.");
            }

            if (!Enum.IsDefined(typeof(SubFaction), subFaction))
            {
                throw new ArgumentOutOfRangeException(nameof(subFaction), subFaction, "Undefined SubFaction.");
            }

            if (!Enum.IsDefined(typeof(CardType), cardType))
            {
                throw new ArgumentOutOfRangeException(nameof(cardType), cardType, "Undefined CardType.");
            }

            if (!Enum.IsDefined(typeof(Rarity), rarity))
            {
                throw new ArgumentOutOfRangeException(nameof(rarity), rarity, "Undefined Rarity.");
            }

            if (manaCost < CardCsvSchema.MinManaCost || manaCost > CardCsvSchema.MaxManaCost)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(manaCost),
                    manaCost,
                    "ManaCost must be between 0 and 10 inclusive.");
            }

            if (baseState == null)
            {
                throw new ArgumentNullException(nameof(baseState));
            }

            if (string.IsNullOrWhiteSpace(artAssetPath))
            {
                throw new ArgumentException("ArtAssetPath cannot be null or whitespace.", nameof(artAssetPath));
            }

            CardId = cardId.Trim();
            CardName = cardName.Trim();
            Faction = faction;
            SubFaction = subFaction;
            CardType = cardType;
            Rarity = rarity;
            IsToken = isToken;
            ManaCost = manaCost;
            BaseState = baseState;
            EvolvedState = cardType == CardType.Unit
                ? (evolvedState ?? throw new ArgumentNullException(nameof(evolvedState)))
                : CardStateData.Empty;
            ArtPromptTag = artPromptTag ?? string.Empty;
            ArtAssetPath = artAssetPath.Trim();

            _effectiveEvolvedKeywords = BuildEffectiveEvolvedKeywords(cardType, EvolvedState);
            EffectiveEvolvedKeywords = Array.AsReadOnly(_effectiveEvolvedKeywords);
        }

        /// <summary>
        /// Returns the <see cref="CardStateData"/> corresponding to Base (false) or Evolved (true).
        /// </summary>
        public CardStateData GetState(bool isEvolved)
        {
            return isEvolved ? EvolvedState : BaseState;
        }

        /// <summary>
        /// Returns true if the card possesses the given keyword in its effective Evolved state
        /// (accounting for engine-granted Rush on Units per GDD Section 4.3).
        /// </summary>
        public bool HasEffectiveEvolvedKeyword(CardKeyword keyword)
        {
            for (int i = 0; i < _effectiveEvolvedKeywords.Length; i++)
            {
                if (_effectiveEvolvedKeywords[i].Keyword == keyword)
                {
                    return true;
                }
            }

            return false;
        }

        private static KeywordEntry[] BuildEffectiveEvolvedKeywords(CardType cardType, CardStateData evolvedState)
        {
            if (cardType != CardType.Unit)
            {
                return Array.Empty<KeywordEntry>();
            }

            bool hasRush = evolvedState.HasKeyword(CardKeyword.Rush);
            int count = evolvedState.Keywords.Count + (hasRush ? 0 : 1);
            var result = new KeywordEntry[count];
            for (int i = 0; i < evolvedState.Keywords.Count; i++)
            {
                result[i] = evolvedState.Keywords[i];
            }

            if (!hasRush)
            {
                result[count - 1] = new KeywordEntry(CardKeyword.Rush);
            }

            return result;
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return string.Concat(CardId, " - ", CardName);
        }
    }
}
