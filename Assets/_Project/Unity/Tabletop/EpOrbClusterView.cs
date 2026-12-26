using System.Globalization;
using Aethercrown.Core.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace Aethercrown.Unity.Tabletop
{
    /// <summary>
    /// Presentation-only Evolution Point (EP) orb cluster for either player (Docs/CARD_FRAME_AND_HUD_SPEC.md §3).
    /// - P1 shows 2 orbs locked until Turn 5 ("T5"); P2 shows 3 orbs locked until Turn 4 ("T4").
    /// - Locked orbs render hollow with a lock badge + unlock turn label.
    /// - When the unlock turn arrives, plays a bright scale/color unlock animation across the orbs.
    /// - After a manual Evolution (<see cref="PlayerState.HasManuallyEvolvedThisTurn"/>), remaining unspent orbs
    ///   show a diagonal "spent this turn" slash until next turn, distinct from empty orbs.
    /// - Free auto-Evolution (<see cref="UnitEvolvedEvent.IsManual"/> == false) never touches orb state and
    ///   instead flashes the "FREE" ribbon.
    /// </summary>
    public sealed class EpOrbClusterView : MonoBehaviour
    {
        private const int MaxPossibleOrbs = 3;
        private const float UnlockCelebrationDuration = 0.75f;

        private static readonly Color DefaultAvailableOrbColor = new Color(1.00f, 0.82f, 0.28f, 1.00f);
        private static readonly Color DefaultAvailableEvolveModeColor = new Color(1.00f, 0.96f, 0.72f, 1.00f);
        private static readonly Color DefaultSpentThisTurnOrbColor = new Color(0.76f, 0.62f, 0.26f, 0.68f);
        private static readonly Color DefaultEmptyOrbColor = new Color(0.18f, 0.19f, 0.24f, 0.50f);
        private static readonly Color DefaultLockedHollowOrbColor = new Color(0.32f, 0.34f, 0.42f, 0.48f);

        [Header("EP Orbs (Up to 3: P1 uses 2, P2 uses 3)")]
        [SerializeField] private Image[] _orbImages = new Image[MaxPossibleOrbs];
        [SerializeField] private GameObject[] _spentThisTurnSlashes = new GameObject[MaxPossibleOrbs];

        [Header("Lock Badge & Free Auto-Evolve Ribbon")]
        [SerializeField] private GameObject _lockBadgeObject = null;
        [SerializeField] private Text _unlockLabelText = null;
        [SerializeField] private GameObject _freeEvolveRibbonObject = null;
        [SerializeField] private Text _freeEvolveRibbonText = null;
        [SerializeField] private float _freeRibbonDurationSeconds = 1.4f;

        [Header("Orb Palette")]
        [SerializeField] private Color _availableOrbColor = new Color(1.00f, 0.82f, 0.28f, 1.00f);
        [SerializeField] private Color _availableEvolveModeColor = new Color(1.00f, 0.96f, 0.72f, 1.00f);
        [SerializeField] private Color _spentThisTurnOrbColor = new Color(0.76f, 0.62f, 0.26f, 0.68f);
        [SerializeField] private Color _emptyOrbColor = new Color(0.18f, 0.19f, 0.24f, 0.50f);
        [SerializeField] private Color _lockedHollowOrbColor = new Color(0.32f, 0.34f, 0.42f, 0.48f);

        private int _displayedMaxOrbs;
        private int _displayedAvailableOrbs;
        private int _spentThisTurnSlashCount;
        private bool _isLocked;
        private bool _hasObservedState;
        private bool _wasLocked;
        private bool _reducedMotion;
        private string _unlockLabel = string.Empty;
        private float _freeRibbonTimer;
        private int _freeEvolveFlashCount;
        private float _unlockAnimTimer;
        private int _unlockAnimationCount;

        /// <summary>Gets the number of active orbs for this seat (2 for P1, 3 for P2).</summary>
        public int DisplayedMaxOrbs => _displayedMaxOrbs;

        /// <summary>Gets the current unspent EP count shown.</summary>
        public int DisplayedAvailableOrbs => _displayedAvailableOrbs;

        /// <summary>Gets whether the cluster is currently locked prior to EvoUnlockTurn.</summary>
        public bool IsLocked => _isLocked;

        /// <summary>Gets the unlock turn label (e.g. "T5" for P1, "T4" for P2).</summary>
        public string UnlockLabel => _unlockLabel;

        /// <summary>Gets the count of remaining unspent orbs currently showing the diagonal "spent this turn" slash.</summary>
        public int SpentThisTurnSlashCount => _spentThisTurnSlashCount;

        /// <summary>Gets how many times the "FREE" auto-Evolution ribbon flash has been triggered.</summary>
        public int FreeEvolveFlashCount => _freeEvolveFlashCount;

        /// <summary>Gets whether the "FREE" auto-Evolution ribbon is currently visible.</summary>
        public bool IsFreeRibbonVisible => _freeRibbonTimer > 0f;

        /// <summary>Gets how many times the EP unlock celebration animation has fired (e.g., Turn 4/5 unlock).</summary>
        public int UnlockAnimationCount => _unlockAnimationCount;

        /// <summary>Gets whether the EP unlock celebration animation is currently playing.</summary>
        public bool IsPlayingUnlockAnimation => _unlockAnimTimer > 0f;

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            if (_freeRibbonTimer > 0f)
            {
                _freeRibbonTimer -= dt;
                if (_freeRibbonTimer <= 0f)
                {
                    _freeRibbonTimer = 0f;
                    if (_freeEvolveRibbonObject != null)
                    {
                        _freeEvolveRibbonObject.SetActive(false);
                    }
                }
            }

            if (_unlockAnimTimer > 0f)
            {
                _unlockAnimTimer -= dt;
                float t = 1f - Mathf.Clamp(_unlockAnimTimer / UnlockCelebrationDuration, 0f, 1f);
                float pulseScale = _reducedMotion ? 1.0f : (1f + 0.30f * Mathf.Sin(t * Mathf.PI));
                ApplyOrbScale(pulseScale);

                if (_unlockAnimTimer <= 0f)
                {
                    _unlockAnimTimer = 0f;
                    ApplyOrbScale(1f);
                }
            }
        }

        /// <summary>
        /// Refreshes the EP orb cluster strictly from a read-only <see cref="PlayerState"/> snapshot.
        /// Detects the locked -&gt; unlocked turn transition and triggers the unlock orb animation.
        /// </summary>
        public void Refresh(PlayerState player, bool isSelectingEvolveTarget = false, bool reducedMotion = false)
        {
            if (player == null)
            {
                return;
            }

            _reducedMotion = reducedMotion;

            int maxOrbs = player.MaxEP < 0 ? 0 : (player.MaxEP > MaxPossibleOrbs ? MaxPossibleOrbs : player.MaxEP);
            int currentEp = player.CurrentEP < 0 ? 0 : (player.CurrentEP > maxOrbs ? maxOrbs : player.CurrentEP);
            bool locked = player.TurnNumber < player.EvoUnlockTurn;
            bool manualSpentThisTurn = !locked && player.HasManuallyEvolvedThisTurn;

            // Detect unlock turn arrival (locked -> unlocked) and play orb unlock animation.
            if (_hasObservedState && _wasLocked && !locked)
            {
                TriggerUnlockCelebration();
            }

            _hasObservedState = true;
            _wasLocked = locked;

            _displayedMaxOrbs = maxOrbs;
            _displayedAvailableOrbs = currentEp;
            _isLocked = locked;
            _unlockLabel = "T" + player.EvoUnlockTurn.ToString(CultureInfo.InvariantCulture);
            _spentThisTurnSlashCount = 0;

            if (_lockBadgeObject != null)
            {
                _lockBadgeObject.SetActive(locked);
            }

            if (_unlockLabelText != null)
            {
                _unlockLabelText.text = _unlockLabel;
                _unlockLabelText.gameObject.SetActive(locked);
            }

            Color availColor = _availableOrbColor.a > 0.01f ? _availableOrbColor : DefaultAvailableOrbColor;
            Color modeColor = _availableEvolveModeColor.a > 0.01f ? _availableEvolveModeColor : DefaultAvailableEvolveModeColor;
            Color spentColor = _spentThisTurnOrbColor.a > 0.01f ? _spentThisTurnOrbColor : DefaultSpentThisTurnOrbColor;
            Color emptyColor = _emptyOrbColor.a > 0.01f ? _emptyOrbColor : DefaultEmptyOrbColor;
            Color lockedColor = _lockedHollowOrbColor.a > 0.01f ? _lockedHollowOrbColor : DefaultLockedHollowOrbColor;

            for (int i = 0; i < MaxPossibleOrbs; i++)
            {
                bool seatHasOrb = i < maxOrbs;
                Image orbImg = _orbImages != null && i < _orbImages.Length ? _orbImages[i] : null;
                GameObject slashObj = _spentThisTurnSlashes != null && i < _spentThisTurnSlashes.Length ? _spentThisTurnSlashes[i] : null;

                if (orbImg != null)
                {
                    orbImg.gameObject.SetActive(seatHasOrb);
                }

                if (!seatHasOrb)
                {
                    if (slashObj != null)
                    {
                        slashObj.SetActive(false);
                    }

                    continue;
                }

                bool orbRemaining = i < currentEp;
                bool showSlash = manualSpentThisTurn && orbRemaining;
                if (showSlash)
                {
                    _spentThisTurnSlashCount++;
                }

                if (slashObj != null)
                {
                    slashObj.SetActive(showSlash);
                }

                if (orbImg != null)
                {
                    if (locked)
                    {
                        orbImg.color = lockedColor;
                    }
                    else if (showSlash)
                    {
                        orbImg.color = spentColor;
                    }
                    else if (orbRemaining)
                    {
                        orbImg.color = isSelectingEvolveTarget ? modeColor : availColor;
                    }
                    else
                    {
                        orbImg.color = emptyColor;
                    }
                }
            }
        }

        /// <summary>Resets unlock tracking at the start of a new match.</summary>
        public void ResetMatchState()
        {
            _hasObservedState = false;
            _wasLocked = false;
            _unlockAnimTimer = 0f;
            ApplyOrbScale(1f);
        }

        /// <summary>Triggers the orb unlock celebration animation when EvoUnlockTurn hits.</summary>
        public void TriggerUnlockCelebration()
        {
            _unlockAnimationCount++;
            _unlockAnimTimer = UnlockCelebrationDuration;
            if (!_reducedMotion)
            {
                ApplyOrbScale(1.24f);
            }
        }

        /// <summary>
        /// Triggers the "FREE" auto-Evolution ribbon flash (e.g., Ascension Rite / NEU_007)
        /// without modifying any orb state or spent-this-turn slash.
        /// </summary>
        public void TriggerFreeEvolveFlash()
        {
            _freeEvolveFlashCount++;
            _freeRibbonTimer = _freeRibbonDurationSeconds > 0.05f ? _freeRibbonDurationSeconds : 1.4f;

            if (_freeEvolveRibbonText != null)
            {
                _freeEvolveRibbonText.text = "FREE";
            }

            if (_freeEvolveRibbonObject != null)
            {
                _freeEvolveRibbonObject.SetActive(true);
            }
        }

        private void ApplyOrbScale(float scale)
        {
            if (_orbImages == null)
            {
                return;
            }

            Vector3 s = new Vector3(scale, scale, 1f);
            for (int i = 0; i < _orbImages.Length; i++)
            {
                if (_orbImages[i] != null && _orbImages[i].gameObject.activeSelf)
                {
                    _orbImages[i].transform.localScale = s;
                }
            }
        }
    }
}
