using System;
using System.Globalization;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Simulation;
using Aethercrown.Unity.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aethercrown.Unity.Tabletop
{
    /// <summary>
    /// Presentation-only Unity UI controller for PF_CardView.prefab implementing Docs/CARD_FRAME_AND_HUD_SPEC.md.
    /// Renders read-only projections of <see cref="CardInstance"/> / <see cref="CardData"/> with:
    /// - Triple-encoded faction silhouettes, palettes, and crest badges driven strictly from <see cref="Faction"/> / <see cref="SubFaction"/>
    /// - Shared Evolved overlay (3-point white-gold crown notch, 3px inner rim, escalated gold stat badges with upward chevrons)
    /// - Holographic rarity foil (Common matte / Rare tilt sheen / Epic dual-wave / Legendary HSV+parallax+sparkles)
    /// - Bottom-32% gradient text scrim + 1px faction hairline + flipped top name-bar scrim + rich-text rules formatting
    /// - Strict Board vs. Hand display separation (Board hides full rules text and sub-faction glyph)
    /// - Hand playability glow/dim and Board exhaustion (60% dim/desat).
    /// Never mutates Aethercrown.Core state.
    /// </summary>
    public sealed class CardVisualController : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerMoveHandler
    {
        private static readonly int RarityTierPropertyId = Shader.PropertyToID("_RarityTier");
        private static readonly int EvoGlowPropertyId = Shader.PropertyToID("_EvoGlow");
        private static readonly int HoloTiltPropertyId = Shader.PropertyToID("_HoloTilt");

        private const int FactionSlotCount = 6;

        [Header("Foil Shader & Visual Layers")]
        [SerializeField] private Material _foilMaterialTemplate = null;
        [SerializeField] private Image _artworkImage = null;
        [SerializeField] private Image _frameTrimImage = null;
        [SerializeField] private Image _evolvedAuraImage = null;
        [SerializeField] private Image _evolvedOverlayImage = null;
        [SerializeField] private Image _legendarySparkleOverlay = null;
        [SerializeField] private Image _selectionHighlightImage = null;

        [Header("Spec Faction Frames, Crests & Badges (Indexed by Faction enum 0..5)")]
        [SerializeField] private Sprite[] _factionFrameSprites = new Sprite[FactionSlotCount];
        [SerializeField] private Sprite[] _factionCrestSprites = new Sprite[FactionSlotCount];
        [SerializeField] private Image _crestBadgeImage = null;
        [SerializeField] private Text _crestFallbackText = null;
        [SerializeField] private Image _manaGemImage = null;
        [SerializeField] private Image _rarityGemImage = null;

        [Header("Scrims & Hairline (Spec §4)")]
        [SerializeField] private Image _topNameScrimImage = null;
        [SerializeField] private Image _bottomRulesScrimImage = null;
        [SerializeField] private Image _rulesScrimHairlineImage = null;

        [Header("Stat Badges & Relic Countdown")]
        [SerializeField] private RectTransform _attackBadgeRoot = null;
        [SerializeField] private Image _attackBadgeImage = null;
        [SerializeField] private GameObject _attackEvoChevron = null;
        [SerializeField] private RectTransform _healthBadgeRoot = null;
        [SerializeField] private Image _healthBadgeImage = null;
        [SerializeField] private GameObject _healthEvoChevron = null;
        [SerializeField] private GameObject _relicCountdownBadge = null;
        [SerializeField] private Text _relicCountdownText = null;

        [Header("Playability & Exhaustion Overlays")]
        [SerializeField] private Image _playableTopGlowImage = null;
        [SerializeField] private Image _unplayableDimOverlay = null;
        [SerializeField] private Image _exhaustedDimOverlay = null;

        [Header("Keyword Overlays")]
        [SerializeField] private GameObject _wardBadge = null;
        [SerializeField] private GameObject _barrierBadge = null;
        [SerializeField] private GameObject _stealthOverlay = null;

        [Header("Card Labels")]
        [SerializeField] private Text _nameText = null;
        [SerializeField] private Text _subFactionGlyphText = null;
        [SerializeField] private Text _typeRibbonText = null;
        [SerializeField] private Text _manaText = null;
        [SerializeField] private Text _attackText = null;
        [SerializeField] private Text _healthText = null;
        [SerializeField] private Text _rulesText = null;
        [SerializeField] private Text _keywordBadgeText = null;

        [Header("Interaction")]
        [SerializeField] private Button _interactionButton = null;

        [Header("Trim & Aura Palette")]
        [SerializeField] private Color _baseTrimColor = new Color(0.58f, 0.54f, 0.48f, 1f);
        [SerializeField] private Color _ascendedGoldTrimColor = new Color(1.0f, 0.92f, 0.62f, 1f);
        [SerializeField] private Color _evolvedAuraColor = new Color(1.0f, 0.92f, 0.55f, 0.90f);
        [SerializeField] private Color _baseStatBadgeColor = new Color(0.14f, 0.16f, 0.22f, 0.95f);

        private Material _runtimeFoilMaterial;
        private int _boundInstanceId = PlayerAction.NoTarget;
        private CardData _boundDefinition;
        private bool _boundIsEvolved;
        private int _boundManaCost;
        private int _boundMaxHealth;
        private KeywordMask _boundKeywords;
        private CardDisplayMode _displayMode = CardDisplayMode.Hand;
        private bool _isPlayableInHand = true;
        private bool _hasSufficientMana = true;
        private bool _isExhaustedOnBoard;
        private float _baseScale = 1f;
        private float _handHoverScale = 1.06f;
        private float _handHoverRaisePixels = 48f;
        private bool _hasStoredHoverOrigin;
        private Vector2 _hoverOriginAnchoredPos;
        private Action<int> _onCardClicked;
        private Action<CardData, bool> _onCardHovered;
        private bool _isHovered;

        /// <summary>Gets the runtime InstanceId currently displayed by this card view.</summary>
        public int BoundInstanceId => _boundInstanceId;

        /// <summary>Gets the read-only <see cref="CardData"/> currently displayed.</summary>
        public CardData BoundDefinition => _boundDefinition;

        /// <summary>Gets whether the bound view is currently displaying its Evolved state.</summary>
        public bool BoundIsEvolved => _boundIsEvolved;

        /// <summary>Gets the current display mode (Hand, Board, or Inspect).</summary>
        public CardDisplayMode DisplayMode => _displayMode;

        /// <summary>Gets whether this card is currently hovered.</summary>
        public bool IsHovered => _isHovered;

        /// <summary>Gets the base visual scale configured for this card view (e.g., 0.85 in Hand).</summary>
        public float BaseScale => _baseScale;

        /// <summary>Gets whether this card is currently styled as playable in hand.</summary>
        public bool IsPlayableInHand => _isPlayableInHand;

        /// <summary>Gets whether this card is currently styled as exhausted on board (60% dim/desat).</summary>
        public bool IsExhaustedOnBoard => _isExhaustedOnBoard;

        /// <summary>Gets the formatted rich-text rules string currently displayed.</summary>
        public string DisplayedRulesText => _rulesText != null ? _rulesText.text : string.Empty;

        /// <summary>Gets the formatted type ribbon string currently displayed.</summary>
        public string DisplayedTypeRibbonText => _typeRibbonText != null ? _typeRibbonText.text : string.Empty;

        /// <summary>Gets the sub-faction glyph currently displayed.</summary>
        public string DisplayedSubFactionGlyph => _subFactionGlyphText != null ? _subFactionGlyphText.text : string.Empty;

        /// <summary>Gets the formatted keyword icon badge text currently displayed.</summary>
        public string DisplayedKeywordBadgeText => _keywordBadgeText != null ? _keywordBadgeText.text : string.Empty;

        /// <summary>Gets whether the Evolved crown/rim overlay is currently active.</summary>
        public bool IsEvolvedOverlayActive => _evolvedOverlayImage != null && _evolvedOverlayImage.gameObject.activeSelf;

        /// <summary>Gets whether the bottom rules scrim is currently active.</summary>
        public bool IsBottomRulesScrimActive => _bottomRulesScrimImage != null && _bottomRulesScrimImage.gameObject.activeSelf;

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

            _boundMaxHealth = instance.MaxHealth;
            BindInternal(
                instance.Definition,
                instance.InstanceId,
                instance.IsEvolved,
                instance.CurrentManaCost,
                instance.CurrentAttack,
                instance.CurrentHealth,
                instance.MaxHealth,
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

            CardStateData state = definition.GetState(isEvolved);
            int derivedMaxHealth = currentHealth > state.Health ? currentHealth : state.Health;
            _boundMaxHealth = derivedMaxHealth;

            BindInternal(
                definition,
                instanceId,
                isEvolved,
                currentManaCost,
                currentAttack,
                currentHealth,
                derivedMaxHealth,
                activeKeywords,
                onCardClicked,
                onCardHovered);
        }

        private void BindInternal(
            CardData definition,
            int instanceId,
            bool isEvolved,
            int currentManaCost,
            int currentAttack,
            int currentHealth,
            int maxHealth,
            KeywordMask activeKeywords,
            Action<int> onCardClicked,
            Action<CardData, bool> onCardHovered)
        {
            _boundInstanceId = instanceId;
            _boundDefinition = definition;
            _boundIsEvolved = isEvolved;
            _boundManaCost = currentManaCost;
            _boundMaxHealth = maxHealth;
            _boundKeywords = activeKeywords;
            _onCardClicked = onCardClicked;
            _onCardHovered = onCardHovered;

            EnsureRuntimeFoilMaterial();

            // 1. Artwork with automatic _evo -> Base -> graceful faction-colored placeholder fallback
            RefreshArtworkAppearance();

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

            // 4. Faction Frame Silhouette, Crest Badge & Shared Evolved Overlay (Spec §1-§2)
            ApplyFactionFrameAndCrest(definition.Faction, isEvolved);

            if (_evolvedAuraImage != null)
            {
                _evolvedAuraImage.color = _evolvedAuraColor;
                _evolvedAuraImage.gameObject.SetActive(isEvolved && _displayMode != CardDisplayMode.Board);
            }

            if (_evolvedOverlayImage != null)
            {
                _evolvedOverlayImage.color = CardFrameTheme.AscendedWhiteGoldColor;
                _evolvedOverlayImage.gameObject.SetActive(isEvolved);
            }

            // 5. Labels strictly from CardData.GetState(isEvolved)
            CardStateData activeState = definition.GetState(isEvolved);
            Color factionAccent = CardFrameTheme.GetFactionAccentColor(definition.Faction);

            if (_rulesScrimHairlineImage != null)
            {
                _rulesScrimHairlineImage.color = isEvolved ? CardFrameTheme.AscendedWhiteGoldColor : factionAccent;
            }

            if (_manaGemImage != null)
            {
                _manaGemImage.color = factionAccent;
            }

            if (_rarityGemImage != null)
            {
                _rarityGemImage.color = CardFrameTheme.GetRarityGemColor(definition.Rarity);
            }

            if (_nameText != null)
            {
                _nameText.text = definition.CardName;
            }

            if (_subFactionGlyphText != null)
            {
                _subFactionGlyphText.text = CardFrameTheme.GetSubFactionGlyph(definition.SubFaction);
                _subFactionGlyphText.color = factionAccent;
            }

            if (_typeRibbonText != null)
            {
                _typeRibbonText.text = CardFrameTheme.FormatTypeRibbon(definition.CardType, definition.SubFaction);
            }

            if (_manaText != null)
            {
                _manaText.text = currentManaCost.ToString(CultureInfo.InvariantCulture);
                _manaText.color = _hasSufficientMana
                    ? CardFrameTheme.GetManaNumeralColor(currentManaCost, definition.ManaCost)
                    : CardFrameTheme.PenalizedStatColor;
            }

            // 6. Stat Badges (Unit = ATK + HP, Relic = centered Countdown hourglass, Spell = none)
            bool isUnit = definition.CardType == CardType.Unit;
            bool isRelic = definition.CardType == CardType.Relic;
            Vector3 badgeScale = isEvolved ? new Vector3(1.15f, 1.15f, 1f) : Vector3.one;

            if (_attackBadgeRoot != null)
            {
                _attackBadgeRoot.gameObject.SetActive(isUnit);
                _attackBadgeRoot.localScale = badgeScale;
            }

            if (_attackBadgeImage != null)
            {
                _attackBadgeImage.color = isEvolved ? CardFrameTheme.EvolvedStatGoldColor : _baseStatBadgeColor;
            }

            if (_attackEvoChevron != null)
            {
                _attackEvoChevron.SetActive(isUnit && isEvolved);
            }

            if (_attackText != null)
            {
                _attackText.gameObject.SetActive(isUnit);
                if (isUnit)
                {
                    _attackText.text = currentAttack.ToString(CultureInfo.InvariantCulture);
                    _attackText.color = CardFrameTheme.GetAttackNumeralColor(currentAttack, activeState.Attack);
                }
            }

            if (_healthBadgeRoot != null)
            {
                _healthBadgeRoot.gameObject.SetActive(isUnit);
                _healthBadgeRoot.localScale = badgeScale;
            }

            if (_healthBadgeImage != null)
            {
                _healthBadgeImage.color = isEvolved ? CardFrameTheme.EvolvedStatGoldColor : _baseStatBadgeColor;
            }

            if (_healthEvoChevron != null)
            {
                _healthEvoChevron.SetActive(isUnit && isEvolved);
            }

            if (_healthText != null)
            {
                bool showLegacyHealthForRelic = isRelic && _relicCountdownBadge == null && currentHealth > 0;
                bool showHealth = isUnit || showLegacyHealthForRelic;
                _healthText.gameObject.SetActive(showHealth);
                if (showHealth)
                {
                    _healthText.text = currentHealth.ToString(CultureInfo.InvariantCulture);
                    _healthText.color = isUnit
                        ? CardFrameTheme.GetHealthNumeralColor(currentHealth, maxHealth, activeState.Health)
                        : CardFrameTheme.BaseStatColor;
                }
            }

            if (_relicCountdownBadge != null)
            {
                bool showCountdown = isRelic && currentHealth > 0;
                _relicCountdownBadge.SetActive(showCountdown);
                if (_relicCountdownText != null && showCountdown)
                {
                    _relicCountdownText.text = "⌛ " + currentHealth.ToString(CultureInfo.InvariantCulture);
                }
            }

            // 7. Rich-Text Rules & Keyword Row (Spec §1 & §4)
            if (_rulesText != null)
            {
                _rulesText.supportRichText = true;
                _rulesText.color = CardFrameTheme.RulesBodyColor;
                _rulesText.lineSpacing = 1.25f;
                _rulesText.text = CardFrameTheme.FormatRichRulesText(activeState.CardText, definition.Faction);
            }

            if (_keywordBadgeText != null)
            {
                _keywordBadgeText.text = CardFrameTheme.FormatKeywordIconsWithOverflow(activeKeywords, 3);
            }

            // 8. Combat keyword overlays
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

            ApplyDisplayModeVisibility();
            ApplyPlayableAndExhaustedOverlays();
        }

        /// <summary>
        /// Switches between Hand, Board, and Inspect presentation modes per Spec §0.3 ("Board != Hand").
        /// </summary>
        public void SetDisplayMode(CardDisplayMode mode)
        {
            _displayMode = mode;
            ApplyDisplayModeVisibility();
            ApplyPlayableAndExhaustedOverlays();
            if (_evolvedAuraImage != null)
            {
                _evolvedAuraImage.gameObject.SetActive(_boundIsEvolved && _displayMode != CardDisplayMode.Board);
            }
        }

        /// <summary>
        /// Updates Hand playability cues (soft white top-edge glow when playable; 55% dim overlay when unplayable).
        /// </summary>
        public void SetPlayableState(bool isPlayable, bool hasSufficientMana)
        {
            _isPlayableInHand = isPlayable;
            _hasSufficientMana = hasSufficientMana;

            if (_manaText != null && _boundDefinition != null)
            {
                _manaText.color = _hasSufficientMana
                    ? CardFrameTheme.GetManaNumeralColor(_boundManaCost, _boundDefinition.ManaCost)
                    : CardFrameTheme.PenalizedStatColor;
            }

            ApplyPlayableAndExhaustedOverlays();
        }

        /// <summary>
        /// Updates Board readiness/exhaustion visual state (60% dim/desaturation when exhausted per Spec §2).
        /// </summary>
        public void SetExhaustedState(bool isExhausted)
        {
            _isExhaustedOnBoard = isExhausted;
            RefreshArtworkAppearance();
            ApplyPlayableAndExhaustedOverlays();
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
                    baseColor = new Color(0.76f, 0.60f, 0.24f, 1f);
                    break;
                case Faction.Umbral:
                    baseColor = new Color(0.30f, 0.16f, 0.42f, 1f);
                    break;
                case Faction.Sylvan:
                    baseColor = new Color(0.16f, 0.48f, 0.30f, 1f);
                    break;
                case Faction.Pyroclast:
                    baseColor = new Color(0.68f, 0.22f, 0.14f, 1f);
                    break;
                case Faction.Astral:
                    baseColor = new Color(0.16f, 0.32f, 0.64f, 1f);
                    break;
                default:
                    baseColor = new Color(0.42f, 0.40f, 0.38f, 1f);
                    break;
            }

            if (!isEvolved)
            {
                return baseColor;
            }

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

        /// <summary>
        /// Sets the resting presentation scale (e.g., 0.85f for bottom-center hand cards, 0.82f for board slots)
        /// and updates the card's transform immediately.
        /// </summary>
        public void SetBasePresentationScale(float baseScale, float hoverScale = 1.06f, float hoverRaisePixels = 48f)
        {
            _baseScale = baseScale > 0.1f ? baseScale : 1f;
            _handHoverScale = hoverScale > _baseScale ? hoverScale : _baseScale;
            _handHoverRaisePixels = hoverRaisePixels >= 0f ? hoverRaisePixels : 0f;
            _hasStoredHoverOrigin = false;
            if (!_isHovered)
            {
                transform.localScale = new Vector3(_baseScale, _baseScale, 1f);
            }
        }

        /// <inheritdoc />
        public void OnPointerEnter(PointerEventData eventData)
        {
            _isHovered = true;
            UpdateTiltFromPointer(eventData);
            ApplyHandHoverState(true);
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
            ApplyHandHoverState(false);
        }

        private void ApplyHandHoverState(bool hovered)
        {
            if (_displayMode != CardDisplayMode.Hand)
            {
                return;
            }

            RectTransform rt = transform as RectTransform;
            if (hovered)
            {
                if (rt != null && !_hasStoredHoverOrigin)
                {
                    _hoverOriginAnchoredPos = rt.anchoredPosition;
                    _hasStoredHoverOrigin = true;
                }

                transform.localScale = new Vector3(_handHoverScale, _handHoverScale, 1f);
                if (rt != null && _handHoverRaisePixels > 0f)
                {
                    rt.anchoredPosition = new Vector2(_hoverOriginAnchoredPos.x, _hoverOriginAnchoredPos.y + _handHoverRaisePixels);
                }

                transform.SetAsLastSibling();
            }
            else
            {
                transform.localScale = new Vector3(_baseScale, _baseScale, 1f);
                if (rt != null && _hasStoredHoverOrigin)
                {
                    rt.anchoredPosition = _hoverOriginAnchoredPos;
                    _hasStoredHoverOrigin = false;
                }
            }
        }

        private void ApplyFactionFrameAndCrest(Faction faction, bool isEvolved)
        {
            int idx = (int)faction;
            Sprite frameSprite = _factionFrameSprites != null && idx >= 0 && idx < _factionFrameSprites.Length
                ? _factionFrameSprites[idx]
                : null;
            Sprite crestSprite = _factionCrestSprites != null && idx >= 0 && idx < _factionCrestSprites.Length
                ? _factionCrestSprites[idx]
                : null;

            if (_frameTrimImage != null)
            {
                if (frameSprite != null)
                {
                    _frameTrimImage.sprite = frameSprite;
                    // Keep faction silhouette art dominant; gold is an accent overlay rather than a repaint (Spec §2).
                    _frameTrimImage.color = Color.white;
                }
                else
                {
                    _frameTrimImage.color = isEvolved
                        ? _ascendedGoldTrimColor
                        : GetFactionFrameTrimColor(faction, _baseTrimColor);
                }
            }

            if (_crestBadgeImage != null)
            {
                _crestBadgeImage.sprite = crestSprite;
                _crestBadgeImage.gameObject.SetActive(crestSprite != null);
                _crestBadgeImage.color = Color.white;
            }

            if (_crestFallbackText != null)
            {
                _crestFallbackText.text = CardFrameTheme.GetFactionCrestGlyph(faction);
                _crestFallbackText.color = CardFrameTheme.GetFactionAccentColor(faction);
                _crestFallbackText.gameObject.SetActive(crestSprite == null);
            }
        }

        private void RefreshArtworkAppearance()
        {
            if (_artworkImage == null || _boundDefinition == null)
            {
                return;
            }

            Sprite loadedSprite = LoadCardSpriteWithEvoFallback(_boundDefinition, _boundIsEvolved);
            Color baseTint;
            if (loadedSprite != null)
            {
                _artworkImage.sprite = loadedSprite;
                baseTint = Color.white;
            }
            else
            {
                _artworkImage.sprite = null;
                baseTint = GetFactionPlaceholderColor(_boundDefinition.Faction, _boundIsEvolved);
            }

            // Spec §2: Exhausted board units desaturate/dim to 60%; Stealth reduces portrait opacity to 70%.
            if (_displayMode == CardDisplayMode.Board && _isExhaustedOnBoard)
            {
                float lum = baseTint.r * 0.299f + baseTint.g * 0.587f + baseTint.b * 0.114f;
                baseTint = new Color(
                    Mathf.Lerp(lum, baseTint.r, 0.40f) * 0.65f,
                    Mathf.Lerp(lum, baseTint.g, 0.40f) * 0.65f,
                    Mathf.Lerp(lum, baseTint.b, 0.40f) * 0.65f,
                    baseTint.a);
            }

            if (KeywordMaskHelper.Has(_boundKeywords, KeywordMask.Stealth))
            {
                baseTint = new Color(baseTint.r, baseTint.g, baseTint.b, 0.70f);
            }

            _artworkImage.color = baseTint;
        }

        private void ApplyDisplayModeVisibility()
        {
            bool showFullCardFace = _displayMode != CardDisplayMode.Board;

            if (_bottomRulesScrimImage != null)
            {
                _bottomRulesScrimImage.gameObject.SetActive(showFullCardFace);
            }

            if (_rulesScrimHairlineImage != null)
            {
                _rulesScrimHairlineImage.gameObject.SetActive(showFullCardFace);
            }

            if (_rulesText != null)
            {
                _rulesText.gameObject.SetActive(showFullCardFace);
            }

            if (_typeRibbonText != null)
            {
                _typeRibbonText.gameObject.SetActive(showFullCardFace);
            }

            if (_rarityGemImage != null)
            {
                _rarityGemImage.gameObject.SetActive(showFullCardFace);
            }

            if (_subFactionGlyphText != null)
            {
                bool hasGlyph = _boundDefinition != null && !string.IsNullOrEmpty(CardFrameTheme.GetSubFactionGlyph(_boundDefinition.SubFaction));
                _subFactionGlyphText.gameObject.SetActive(showFullCardFace && hasGlyph);
            }

            if (_topNameScrimImage != null)
            {
                _topNameScrimImage.gameObject.SetActive(true);
            }
        }

        private void ApplyPlayableAndExhaustedOverlays()
        {
            bool isHand = _displayMode == CardDisplayMode.Hand;
            bool isBoard = _displayMode == CardDisplayMode.Board;

            if (_playableTopGlowImage != null)
            {
                _playableTopGlowImage.gameObject.SetActive(isHand && _isPlayableInHand);
            }

            if (_unplayableDimOverlay != null)
            {
                _unplayableDimOverlay.gameObject.SetActive(isHand && !_isPlayableInHand);
            }

            if (_exhaustedDimOverlay != null)
            {
                _exhaustedDimOverlay.gameObject.SetActive(isBoard && _isExhaustedOnBoard);
            }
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
    }
}
