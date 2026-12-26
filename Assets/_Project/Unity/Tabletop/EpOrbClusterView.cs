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
    /// - After a manual Evolution (<see cref="PlayerState.HasManuallyEvolvedThisTurn"/>), remaining unspent orbs
    ///   show a diagonal "spent this turn" slash until next turn, distinct from empty orbs.
    /// - Free auto-Evolution (<see cref="UnitEvolvedEvent.IsManual"/> == false) never touches orb state and
    ///   instead flashes the "FREE" ribbon.
    /// </summary>
    public sealed class EpOrbClusterView : MonoBehaviour
    {
        private const int MaxPossibleOrbs = 3;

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
        [SerializeField] private Color _spentThisTurnOrbColor = new Color(0.76f, 0.62f, 0.26f, 0.62f);
        [SerializeField] private Color _emptyOrbColor = new Color(0.18f, 0.19f, 0.24f, 0.45f);
        [SerializeField] private Color _lockedHollowOrbColor = new Color(0.32f, 0.34f, 0.42f, 0.38f);

        private int _displayedMaxOrbs;
        private int _displayedAvailableOrbs;
        private int _spentThisTurnSlashCount;
        private bool _isLocked;
        private string _unlockLabel = string.Empty;
        private float _freeRibbonTimer;
        private int _freeEvolveFlashCount;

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

        private void Update()
        {
            if (_freeRibbonTimer > 0f)
            {
                _freeRibbonTimer -= Time.deltaTime;
                if (_freeRibbonTimer <= 0f)
                {
                    _freeRibbonTimer = 0f;
                    if (_freeEvolveRibbonObject != null)
                    {
                        _freeEvolveRibbonObject.SetActive(false);
                    }
                }
            }
        }

        /// <summary>
        /// Refreshes the EP orb cluster strictly from a read-only <see cref="PlayerState"/> snapshot.
        /// </summary>
        public void Refresh(PlayerState player, bool isSelectingEvolveTarget = false)
        {
            if (player == null)
            {
                return;
            }

            int maxOrbs = player.MaxEP < 0 ? 0 : (player.MaxEP > MaxPossibleOrbs ? MaxPossibleOrbs : player.MaxEP);
            int currentEp = player.CurrentEP < 0 ? 0 : (player.CurrentEP > maxOrbs ? maxOrbs : player.CurrentEP);
            bool locked = player.TurnNumber < player.EvoUnlockTurn;
            bool manualSpentThisTurn = !locked && player.HasManuallyEvolvedThisTurn;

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
                        orbImg.color = _lockedHollowOrbColor;
                    }
                    else if (showSlash)
                    {
                        orbImg.color = _spentThisTurnOrbColor;
                    }
                    else if (orbRemaining)
                    {
                        orbImg.color = isSelectingEvolveTarget ? _availableEvolveModeColor : _availableOrbColor;
                    }
                    else
                    {
                        orbImg.color = _emptyOrbColor;
                    }
                }
            }
        }

        /// <summary>
        /// Triggers the "FREE" auto-Evolution ribbon flash (e.g., Ascension Rite / NEU_007)
        /// without modifying any orb state or spent-this-turn slash.
        /// </summary>
        public void TriggerFreeEvolveFlash()
        {
            _freeEvolveFlashCount++;
            _freeRibbonTimer = _freeRibbonDurationSeconds;

            if (_freeEvolveRibbonText != null)
            {
                _freeEvolveRibbonText.text = "FREE";
            }

            if (_freeEvolveRibbonObject != null)
            {
                _freeEvolveRibbonObject.SetActive(true);
            }
        }
    }
}
