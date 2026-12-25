using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Simulation;
using Aethercrown.Unity.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aethercrown.Unity.Tabletop
{
    /// <summary>
    /// Presentation-only Unity UI controller for PF_CardView.prefab.
    /// Renders read-only projections of <see cref="CardInstance"/> / <see cref="CardData"/> with
    /// holographic rarity foil (Common matte / Rare tilt sheen / Epic dual-wave / Legendary HSV+parallax+sparkles),
    /// Evolved aura + Ascended Gold trim, automatic _evo art fallback to Base art, and graceful
    /// faction-colored placeholder fallbacks when PNG portraits are not yet present in Assets/_Project/Art/Cards/.
    /// Never mutates Aethercrown.Core state.
    /// </summary>
    public sealed class CardVisualController : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerMoveHandler
    {
        private static readonly int RarityTierPropertyId = Shader.PropertyToID("_RarityTier");
        private static readonly int EvoGlowPropertyId = Shader.PropertyToID("_EvoGlow");
        private static readonly int HoloTiltPropertyId = Shader.PropertyToID("_HoloTilt");

        [Header("Foil Shader & Visual Layers")]
        [SerializeField] private Material _foilMaterialTemplate = null;
        [SerializeField] private Image _artworkImage = null;
        [SerializeField] private Image _cardFaceScrimImage = null;
        [SerializeField] private Image _frameTrimImage = null;
        [SerializeField] private Image _evolvedAuraImage = null;
        [SerializeField] private Image _legendarySparkleOverlay = null;
        [SerializeField] private Image _selectionHighlightImage = null;
        [SerializeField] private Image _manaBadgeImage = null;
        [SerializeField] private Image _unplayableDimOverlay = null;

        [Header("Keyword Overlays")]
        [SerializeField] private GameObject _wardBadge = null;
        [SerializeField] private GameObject _barrierBadge = null;
        [SerializeField] private GameObject _stealthOverlay = null;

        [Header("Card Labels")]
        [SerializeField] private Text _nameText = null;
        [SerializeField] private Text _cardTypeText = null;
        [SerializeField] private Text _manaText = null;
        [SerializeField] private Text _attackText = null;
        [SerializeField] private Text _healthText = null;
        [SerializeField] private Text _rulesText = null;
        [SerializeField] private Text _keywordBadgeText = null;

        [Header("Interaction")]
        [SerializeField] private Button _interactionButton = null;

        [Header("Trim, Scrim & Playability Palette")]
        [SerializeField] private Color _baseTrimColor = new Color(0.58f, 0.54f, 0.48f, 1f);
        [SerializeField] private Color _ascendedGoldTrimColor = new Color(1.0f, 0.86f, 0.38f, 1f);
        [SerializeField] private Color _evolvedAuraColor = new Color(1.0f, 0.92f, 0.55f, 0.90f);
        [SerializeField] private Color _cardFaceScrimColor = new Color(0.05f, 0.06f, 0.10f, 0.82f);
        [SerializeField] private Color _playableManaBadgeColor = new Color(0.10f, 0.44f, 0.88f, 1.0f);
        [SerializeField] private Color _unaffordableManaBadgeColor = new Color(0.58f, 0.14f, 0.18f, 1.0f);
        [SerializeField] private Color _blockedManaBadgeColor = new Color(0.24f, 0.27f, 0.34f, 1.0f);
        [SerializeField] private Color _unplayableDimOverlayColor = new Color(0.05f, 0.06f, 0.10f, 0.50f);

        private Material _runtimeFoilMaterial;
        private int _boundInstanceId = PlayerAction.NoTarget;
        private CardData _boundDefinition;
        private bool _boundIsEvolved;
        private Action<int> _onCardClicked;
        private Action<CardData, bool> _onCardHovered;
        private bool _isHovered;
        private Color _cachedArtworkColor = Color.white;
        private Color _cachedFrameTrimColor = new Color(0.58f, 0.54f, 0.48f, 1f);
        private bool _isPlayableVisual = true;
        private bool _hasSufficientManaVisual = true;
        private Color _currentManaBadgeColor = new Color(0.10f, 0.44f, 0.88f, 1.0f);
        private string _displayedTypeText = string.Empty;
        private string _displayedSummaryText = string.Empty;
        private bool _isScrimActive;

        /// <summary>Gets the runtime InstanceId currently displayed by this card view.</summary>
        public int BoundInstanceId => _boundInstanceId;

        /// <summary>Gets the read-only <see cref="CardData"/> currently displayed.</summary>
        public CardData BoundDefinition => _boundDefinition;

        /// <summary>Gets whether the bound view is currently displaying its Evolved state.</summary>
        public bool BoundIsEvolved => _boundIsEvolved;

        /// <summary>Gets whether this card is currently rendered in its playable (undimmed) state.</summary>
        public bool IsPlayableVisual => _isPlayableVisual;

        /// <summary>Gets whether the active player currently has sufficient Mana for this card's cost badge.</summary>
        public bool HasSufficientManaVisual => _hasSufficientManaVisual;

        /// <summary>Gets the active high-contrast color applied to the cost badge.</summary>
        public Color CurrentManaBadgeColor => _currentManaBadgeColor;

        /// <summary>Gets the compact card-type badge label displayed on the card face.</summary>
        public string DisplayedTypeText => _displayedTypeText;

        /// <summary>Gets the concise 1-line Base/Evolved summary displayed on the card face.</summary>
        public string DisplayedSummaryText => _displayedSummaryText;

        /// <summary>Gets whether the dark legibility scrim is currently active on the card face.</summary>
        public bool IsScrimActive => _isScrimActive;

        private void Awake()
        {
            EnsureRuntimeFoilMaterial();

            if (_interactionButton != null)
            {
                _interactionButton.onClick.AddListener(HandleButtonClicked);
            }
        }

        private void OnDestroy()
        {
            if (_interactionButton != null)
            {
                _interactionButton.onClick.RemoveListener(HandleButtonClicked);
            }

            if (_runtimeFoilMaterial != null)
            {
                Destroy(_runtimeFoilMaterial);
                _runtimeFoilMaterial = null;
            }
        }

        /// <summary>
        /// Binds this view to a read-only <see cref="CardInstance"/> snapshot from Aethercrown.Core.
        /// </summary>
        public void Bind(
            CardInstance instance,
            Action<int> onCardClicked = null,
            Action<CardData, bool> onCardHovered = null)
        {
            if (instance == null)
            {
                throw new ArgumentNullException(nameof(instance));
            }

            Bind(
                instance.Definition,
                instance.InstanceId,
                instance.IsEvolved,
                instance.CurrentManaCost,
                instance.CurrentAttack,
                instance.CurrentHealth,
                instance.ActiveKeywords,
                onCardClicked,
                onCardHovered);
        }

        /// <summary>
        /// Binds this view from explicit read-only projection values.
        /// </summary>
        public void Bind(
            CardData definition,
            int instanceId,
            bool isEvolved,
            int currentManaCost,
            int currentAttack,
            int currentHealth,
            KeywordMask activeKeywords,
            Action<int> onCardClicked = null,
            Action<CardData, bool> onCardHovered = null)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            _boundInstanceId = instanceId;
            _boundDefinition = definition;
            _boundIsEvolved = isEvolved;
            _onCardClicked = onCardClicked;
            _onCardHovered = onCardHovered;

            EnsureRuntimeFoilMaterial();

            // 1. Artwork with automatic _evo -> Base -> graceful faction-colored placeholder fallback
            Sprite loadedSprite = LoadCardSpriteWithEvoFallback(definition, isEvolved);
            _cachedArtworkColor = loadedSprite != null
                ? Color.white
                : GetFactionPlaceholderColor(definition.Faction, isEvolved);

            if (_artworkImage != null)
            {
                _artworkImage.sprite = loadedSprite;
                _artworkImage.color = _cachedArtworkColor;
            }

            // 1b. Dark card-face legibility scrim so Name, Cost, Type, Keywords & 1-line effect read cleanly before PNG art arrives
            _isScrimActive = true;
            if (_cardFaceScrimImage != null)
            {
                _cardFaceScrimImage.color = _cardFaceScrimColor;
                _cardFaceScrimImage.gameObject.SetActive(true);
            }

            // 2. Holographic Foil Material properties (Common=0, Rare=1, Epic=2, Legendary=3 + _EvoGlow)
            if (_runtimeFoilMaterial != null)
            {
                _runtimeFoilMaterial.SetFloat(RarityTierPropertyId, (float)(int)definition.Rarity);
                _runtimeFoilMaterial.SetFloat(EvoGlowPropertyId, isEvolved ? 1f : 0f);
                if (!_isHovered)
                {
                    _runtimeFoilMaterial.SetVector(HoloTiltPropertyId, Vector4.zero);
                }
            }

            // 3. Legendary sparkles overlay
            if (_legendarySparkleOverlay != null)
            {
                _legendarySparkleOverlay.gameObject.SetActive(definition.Rarity == Rarity.Legendary);
            }

            // 4. Evolved aura + Ascended Gold trim (with faction-tinted base trim when not evolved)
            if (_evolvedAuraImage != null)
            {
                _evolvedAuraImage.color = _evolvedAuraColor;
                _evolvedAuraImage.gameObject.SetActive(isEvolved);
            }

            _cachedFrameTrimColor = isEvolved
                ? _ascendedGoldTrimColor
                : GetFactionFrameTrimColor(definition.Faction, _baseTrimColor);
            if (_frameTrimImage != null)
            {
                _frameTrimImage.color = _cachedFrameTrimColor;
            }

            // 5. Card-face labels strictly from CardData.GetState(isEvolved)
            _displayedTypeText = FormatCardTypeLabel(definition, isEvolved);
            _displayedSummaryText = FormatConciseCardFaceSummary(definition, isEvolved);

            if (_nameText != null)
            {
                _nameText.text = definition.CardName;
            }

            if (_cardTypeText != null)
            {
                _cardTypeText.text = _displayedTypeText;
            }

            if (_manaText != null)
            {
                _manaText.text = currentManaCost.ToString(CultureInfo.InvariantCulture);
            }

            if (_attackText != null)
            {
                bool showAttack = definition.CardType == CardType.Unit;
                _attackText.gameObject.SetActive(showAttack);
                if (showAttack)
                {
                    _attackText.text = currentAttack.ToString(CultureInfo.InvariantCulture);
                }
            }

            if (_healthText != null)
            {
                bool showHealth = definition.CardType == CardType.Unit
                    || (definition.CardType == CardType.Relic && currentHealth > 0);
                _healthText.gameObject.SetActive(showHealth);
                if (showHealth)
                {
                    _healthText.text = currentHealth.ToString(CultureInfo.InvariantCulture);
                }
            }

            if (_rulesText != null)
            {
                _rulesText.text = _displayedSummaryText;
            }

            if (_keywordBadgeText != null)
            {
                _keywordBadgeText.text = FormatKeywordBadges(activeKeywords);
            }

            // 6. Combat keyword overlays
            if (_wardBadge != null)
            {
                _wardBadge.SetActive(KeywordMaskHelper.Has(activeKeywords, KeywordMask.Ward));
            }

            if (_barrierBadge != null)
            {
                _barrierBadge.SetActive(KeywordMaskHelper.Has(activeKeywords, KeywordMask.Barrier));
            }

            if (_stealthOverlay != null)
            {
                _stealthOverlay.SetActive(KeywordMaskHelper.Has(activeKeywords, KeywordMask.Stealth));
            }

            // Default to bright playable visuals (hand refresh overrides with live Mana/target playability).
            SetPlayableState(true, true);
        }

        /// <summary>
        /// Updates hand-card playability visuals: dims/tints cards that cannot currently be played
        /// (insufficient <c>CurrentMana</c>, full board, inactive turn, or missing legal targets)
        /// and tints the high-contrast cost badge accordingly while keeping hover-to-inspect active.
        /// </summary>
        public void SetPlayableState(bool isPlayable, bool hasSufficientMana = true)
        {
            _isPlayableVisual = isPlayable;
            _hasSufficientManaVisual = hasSufficientMana;

            if (_unplayableDimOverlay != null)
            {
                _unplayableDimOverlay.color = _unplayableDimOverlayColor;
                _unplayableDimOverlay.gameObject.SetActive(!isPlayable);
            }

            if (_artworkImage != null)
            {
                _artworkImage.color = isPlayable
                    ? _cachedArtworkColor
                    : new Color(
                        _cachedArtworkColor.r * 0.55f,
                        _cachedArtworkColor.g * 0.55f,
                        _cachedArtworkColor.b * 0.55f,
                        _cachedArtworkColor.a);
            }

            if (_frameTrimImage != null)
            {
                _frameTrimImage.color = isPlayable
                    ? _cachedFrameTrimColor
                    : new Color(
                        _cachedFrameTrimColor.r * 0.62f,
                        _cachedFrameTrimColor.g * 0.62f,
                        _cachedFrameTrimColor.b * 0.62f,
                        _cachedFrameTrimColor.a);
            }

            if (isPlayable)
            {
                _currentManaBadgeColor = _playableManaBadgeColor;
            }
            else if (!hasSufficientMana)
            {
                _currentManaBadgeColor = _unaffordableManaBadgeColor;
            }
            else
            {
                _currentManaBadgeColor = _blockedManaBadgeColor;
            }

            if (_manaBadgeImage != null)
            {
                _manaBadgeImage.color = _currentManaBadgeColor;
            }

            if (_manaText != null)
            {
                _manaText.color = isPlayable
                    ? new Color(1.0f, 0.99f, 0.94f, 1.0f)
                    : (!hasSufficientMana
                        ? new Color(1.0f, 0.70f, 0.70f, 1.0f)
                        : new Color(0.76f, 0.80f, 0.86f, 1.0f));
            }
        }

        /// <summary>
        /// Formats a compact card-type badge label (<c>UNIT</c>, <c>EVO UNIT</c>, <c>SPELL</c>, <c>RELIC</c>).
        /// </summary>
        public static string FormatCardTypeLabel(CardData definition, bool isEvolved)
        {
            if (definition == null)
            {
                return string.Empty;
            }

            switch (definition.CardType)
            {
                case CardType.Unit:
                    return isEvolved ? "EVO UNIT" : "UNIT";
                case CardType.Spell:
                    return "SPELL";
                case CardType.Relic:
                    return "RELIC";
                default:
                    return definition.CardType.ToString().ToUpperInvariant();
            }
        }

        /// <summary>
        /// Formats a concise single-line Base or Evolved effect summary directly from
        /// <c>CardData.GetState(isEvolved).CardText</c> for immediate card-face readability.
        /// </summary>
        public static string FormatConciseCardFaceSummary(CardData definition, bool isEvolved, int maxLength = 56)
        {
            if (definition == null)
            {
                return string.Empty;
            }

            string raw = definition.GetState(isEvolved).CardText;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var sb = new StringBuilder(raw.Length);
            bool prevWhitespace = false;
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (ch == '\r' || ch == '\n' || ch == '\t' || ch == ' ')
                {
                    if (!prevWhitespace && sb.Length > 0)
                    {
                        sb.Append(' ');
                        prevWhitespace = true;
                    }
                }
                else
                {
                    sb.Append(ch);
                    prevWhitespace = false;
                }
            }

            string normalized = sb.ToString().Trim();
            if (maxLength > 3 && normalized.Length > maxLength)
            {
                return normalized.Substring(0, maxLength - 3).TrimEnd() + "...";
            }

            return normalized;
        }

        /// <summary>
        /// Toggles the visual selection border (e.g., when chosen as attacker, mulligan target, or card to play).
        /// </summary>
        public void SetSelected(bool selected)
        {
            if (_selectionHighlightImage != null)
            {
                _selectionHighlightImage.gameObject.SetActive(selected);
            }
        }

        /// <summary>
        /// Sets the normalized (-1..1) holographic tilt vector on this card's foil shader instance.
        /// </summary>
        public void SetHoloTilt(Vector2 normalizedTilt)
        {
            if (_runtimeFoilMaterial != null)
            {
                _runtimeFoilMaterial.SetVector(HoloTiltPropertyId, new Vector4(normalizedTilt.x, normalizedTilt.y, 0f, 0f));
            }
        }

        /// <summary>
        /// Triggers pack-opening foil and aura reveal emphasis for high-rarity pulls (Epic/Legendary)
        /// without altering the card's Base printed stats or rules text.
        /// </summary>
        public void PlayPackPullReveal(Rarity pulledRarity)
        {
            EnsureRuntimeFoilMaterial();

            if (pulledRarity == Rarity.Legendary)
            {
                if (_runtimeFoilMaterial != null)
                {
                    _runtimeFoilMaterial.SetFloat(RarityTierPropertyId, (float)(int)Rarity.Legendary);
                    _runtimeFoilMaterial.SetFloat(EvoGlowPropertyId, 0.85f);
                    _runtimeFoilMaterial.SetVector(HoloTiltPropertyId, new Vector4(0.35f, 0.25f, 0f, 0f));
                }

                if (_legendarySparkleOverlay != null)
                {
                    _legendarySparkleOverlay.gameObject.SetActive(true);
                }

                if (_evolvedAuraImage != null)
                {
                    _evolvedAuraImage.color = _evolvedAuraColor;
                    _evolvedAuraImage.gameObject.SetActive(true);
                }

                if (_frameTrimImage != null)
                {
                    _frameTrimImage.color = _ascendedGoldTrimColor;
                }
            }
            else if (pulledRarity == Rarity.Epic)
            {
                if (_runtimeFoilMaterial != null)
                {
                    _runtimeFoilMaterial.SetFloat(RarityTierPropertyId, (float)(int)Rarity.Epic);
                    _runtimeFoilMaterial.SetFloat(EvoGlowPropertyId, 0.35f);
                    _runtimeFoilMaterial.SetVector(HoloTiltPropertyId, new Vector4(0.25f, -0.20f, 0f, 0f));
                }

                if (_evolvedAuraImage != null)
                {
                    _evolvedAuraImage.color = new Color(0.68f, 0.35f, 1.0f, 0.65f);
                    _evolvedAuraImage.gameObject.SetActive(true);
                }
            }
        }

        /// <summary>
        /// Returns a graceful faction-colored fallback tint matching GDD Section 8.2 when PNG artwork is missing.
        /// </summary>
        public static Color GetFactionPlaceholderColor(Faction faction, bool isEvolved)
        {
            Color baseColor;
            switch (faction)
            {
                case Faction.Solara:
                    baseColor = new Color(0.76f, 0.60f, 0.24f, 1f); // Burnished Gold / Sun Amber
                    break;
                case Faction.Umbral:
                    baseColor = new Color(0.30f, 0.16f, 0.42f, 1f); // Obsidian Violet
                    break;
                case Faction.Sylvan:
                    baseColor = new Color(0.16f, 0.48f, 0.30f, 1f); // Lush Emerald
                    break;
                case Faction.Pyroclast:
                    baseColor = new Color(0.68f, 0.22f, 0.14f, 1f); // Molten Crimson
                    break;
                case Faction.Astral:
                    baseColor = new Color(0.16f, 0.32f, 0.64f, 1f); // Deep Sapphire
                    break;
                default:
                    baseColor = new Color(0.42f, 0.40f, 0.38f, 1f); // Slate Bronze
                    break;
            }

            if (!isEvolved)
            {
                return baseColor;
            }

            // Brighten toward Ascended golden-white on Evolved fallback
            return new Color(
                Mathf.Clamp(baseColor.r + 0.22f, 0f, 1f),
                Mathf.Clamp(baseColor.g + 0.20f, 0f, 1f),
                Mathf.Clamp(baseColor.b + 0.12f, 0f, 1f),
                1f);
        }

        /// <summary>
        /// Returns a subtle faction-aligned metallic frame trim color for Base cards.
        /// </summary>
        public static Color GetFactionFrameTrimColor(Faction faction, Color defaultTrim)
        {
            switch (faction)
            {
                case Faction.Solara:
                    return new Color(0.88f, 0.75f, 0.42f, 1f);
                case Faction.Umbral:
                    return new Color(0.58f, 0.35f, 0.72f, 1f);
                case Faction.Sylvan:
                    return new Color(0.36f, 0.72f, 0.48f, 1f);
                case Faction.Pyroclast:
                    return new Color(0.86f, 0.40f, 0.24f, 1f);
                case Faction.Astral:
                    return new Color(0.42f, 0.65f, 0.92f, 1f);
                default:
                    return defaultTrim;
            }
        }

        /// <summary>
        /// Loads the Evolved sprite (&lt;ArtAssetPath&gt;_evo) when Evolved, falling back to Base ArtAssetPath
        /// if the Evolved portrait asset has not yet been authored.
        /// </summary>
        public static Sprite LoadCardSpriteWithEvoFallback(CardData definition, bool isEvolved)
        {
            if (definition == null)
            {
                return null;
            }

            if (isEvolved && !string.IsNullOrEmpty(definition.EvolvedArtAssetPath))
            {
                Sprite evoSprite = Resources.Load<Sprite>(definition.EvolvedArtAssetPath);
                if (evoSprite != null)
                {
                    return evoSprite;
                }
            }

            return !string.IsNullOrEmpty(definition.ArtAssetPath)
                ? Resources.Load<Sprite>(definition.ArtAssetPath)
                : null;
        }

        /// <inheritdoc />
        public void OnPointerEnter(PointerEventData eventData)
        {
            _isHovered = true;
            UpdateTiltFromPointer(eventData);
            AudioManager.Instance?.PlayCardHover();
            if (_boundDefinition != null)
            {
                _onCardHovered?.Invoke(_boundDefinition, _boundIsEvolved);
            }
        }

        /// <inheritdoc />
        public void OnPointerMove(PointerEventData eventData)
        {
            if (_isHovered)
            {
                UpdateTiltFromPointer(eventData);
            }
        }

        /// <inheritdoc />
        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            SetHoloTilt(Vector2.zero);
        }

        private void UpdateTiltFromPointer(PointerEventData eventData)
        {
            if (eventData == null)
            {
                return;
            }

            RectTransform rectTransform = transform as RectTransform;
            if (rectTransform == null)
            {
                return;
            }

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                rectTransform,
                eventData.position,
                eventData.pressEventCamera,
                out Vector2 localPoint))
            {
                Rect rect = rectTransform.rect;
                float nx = rect.width > 0.001f ? Mathf.Clamp(localPoint.x / (rect.width * 0.5f), -1f, 1f) : 0f;
                float ny = rect.height > 0.001f ? Mathf.Clamp(localPoint.y / (rect.height * 0.5f), -1f, 1f) : 0f;
                SetHoloTilt(new Vector2(nx, ny));
            }
        }

        private void EnsureRuntimeFoilMaterial()
        {
            if (_runtimeFoilMaterial != null || _artworkImage == null)
            {
                return;
            }

            if (_foilMaterialTemplate != null)
            {
                _runtimeFoilMaterial = new Material(_foilMaterialTemplate);
                _artworkImage.material = _runtimeFoilMaterial;
            }
            else
            {
                Shader foilShader = Shader.Find("Aethercrown/UI/CardFoil");
                if (foilShader != null)
                {
                    _runtimeFoilMaterial = new Material(foilShader);
                    _artworkImage.material = _runtimeFoilMaterial;
                }
            }
        }

        private void HandleButtonClicked()
        {
            _onCardClicked?.Invoke(_boundInstanceId);
        }

        private static string FormatKeywordBadges(KeywordMask mask)
        {
            if (mask == KeywordMask.None)
            {
                return string.Empty;
            }

            var sb = new StringBuilder();
            AppendIfPresent(sb, mask, KeywordMask.Ward, "Ward");
            AppendIfPresent(sb, mask, KeywordMask.Rush, "Rush");
            AppendIfPresent(sb, mask, KeywordMask.Haste, "Haste");
            AppendIfPresent(sb, mask, KeywordMask.Barrier, "Barrier");
            AppendIfPresent(sb, mask, KeywordMask.Bane, "Bane");
            AppendIfPresent(sb, mask, KeywordMask.Drain, "Drain");
            AppendIfPresent(sb, mask, KeywordMask.Stealth, "Stealth");
            AppendIfPresent(sb, mask, KeywordMask.Countdown, "Countdown");
            AppendIfPresent(sb, mask, KeywordMask.Attune, "Attune");
            return sb.ToString();
        }

        private static void AppendIfPresent(StringBuilder sb, KeywordMask mask, KeywordMask bit, string label)
        {
            if (!KeywordMaskHelper.Has(mask, bit))
            {
                return;
            }

            if (sb.Length > 0)
            {
                sb.Append(" · ");
            }

            sb.Append(label);
        }
    }
}
