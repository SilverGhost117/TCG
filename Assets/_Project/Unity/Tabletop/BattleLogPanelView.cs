using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Simulation;
using Aethercrown.Unity.Audio;
using UnityEngine;
using UnityEngine.UI;

namespace Aethercrown.Unity.Tabletop
{
    /// <summary>
    /// Collapsible right-side Battle Log panel recording every <see cref="GameEvent"/> in plain English:
    /// plays, attacks with damage numbers, deaths, evolves, leader damage/heals, and turn starts.
    /// Color-codes player vs. enemy vs. neutral entries, auto-scrolls to newest, and retains the last 100 entries.
    /// Presentation-only; never mutates Core state.
    /// </summary>
    public sealed class BattleLogPanelView : MonoBehaviour
    {
        /// <summary>Maximum number of battle log entries retained.</summary>
        public const int MaxEntries = 100;

        private const string PlayerColorHex = "#7FD8FF";
        private const string EnemyColorHex = "#FF8A80";
        private const string NeutralColorHex = "#E8DFC8";

        [Header("Collapsible Panel & Scroll View")]
        [SerializeField] private GameObject _drawerPanel = null;
        [SerializeField] private Button _toggleButton = null;
        [SerializeField] private Text _toggleButtonLabel = null;
        [SerializeField] private Text _logBodyText = null;
        [SerializeField] private ScrollRect _scrollRect = null;
        [SerializeField] private bool _startExpanded = false;

        private readonly List<string> _plainEntries = new List<string>(MaxEntries);
        private readonly List<string> _richEntries = new List<string>(MaxEntries);
        private bool _isExpanded;

        /// <summary>Gets whether the battle log drawer is currently expanded.</summary>
        public bool IsExpanded => _isExpanded;

        /// <summary>Gets the retained plain-text entries (up to <see cref="MaxEntries"/>).</summary>
        public IReadOnlyList<string> PlainEntries => _plainEntries;

        /// <summary>Gets the retained Unity rich-text color-coded entries.</summary>
        public IReadOnlyList<string> RichEntries => _richEntries;

        /// <summary>Gets the combined rich text currently rendered in the log body.</summary>
        public string RenderedLogText => _logBodyText != null ? _logBodyText.text : string.Empty;

        private void Awake()
        {
            if (_toggleButton != null)
            {
                _toggleButton.onClick.AddListener(HandleToggleClicked);
            }

            SetExpanded(_startExpanded);
            RefreshToggleLabel();
        }

        private void OnDestroy()
        {
            if (_toggleButton != null)
            {
                _toggleButton.onClick.RemoveListener(HandleToggleClicked);
            }
        }

        /// <summary>Expands or collapses the battle log drawer.</summary>
        public void SetExpanded(bool expanded)
        {
            _isExpanded = expanded;
            if (_drawerPanel != null)
            {
                _drawerPanel.SetActive(_isExpanded);
            }

            RefreshToggleLabel();
            if (_isExpanded)
            {
                ScrollToBottom();
            }
        }

        /// <summary>Toggles the battle log drawer open or closed.</summary>
        public void ToggleExpanded()
        {
            SetExpanded(!_isExpanded);
        }

        /// <summary>Clears all battle log entries at the start of a new match.</summary>
        public void Clear()
        {
            _plainEntries.Clear();
            _richEntries.Clear();
            if (_logBodyText != null)
            {
                _logBodyText.text = "Battle Log ready.";
            }

            RefreshToggleLabel();
        }

        /// <summary>
        /// Formats and appends a <see cref="GameEvent"/> entry in plain English with player/enemy color coding.
        /// </summary>
        public bool AppendEvent(GameEvent evt, GameState readOnlyState, int localPlayerSlot = 0)
        {
            if (!TryFormatEvent(evt, readOnlyState, localPlayerSlot, out string plainLine, out string colorHex))
            {
                return false;
            }

            if (_plainEntries.Count >= MaxEntries)
            {
                _plainEntries.RemoveAt(0);
                _richEntries.RemoveAt(0);
            }

            _plainEntries.Add(plainLine);
            _richEntries.Add("<color=" + colorHex + ">" + plainLine + "</color>");

            RebuildBodyText();
            RefreshToggleLabel();
            ScrollToBottom();
            return true;
        }

        /// <summary>
        /// Formats a single <see cref="GameEvent"/> into plain English and selects Player, Enemy, or Neutral color.
        /// </summary>
        public static bool TryFormatEvent(
            GameEvent evt,
            GameState readOnlyState,
            int localPlayerSlot,
            out string plainText,
            out string colorHex)
        {
            plainText = string.Empty;
            colorHex = NeutralColorHex;
            if (evt == null)
            {
                return false;
            }

            switch (evt)
            {
                case TurnStartedEvent turn:
                {
                    bool isPlayer = turn.PlayerId == localPlayerSlot;
                    colorHex = isPlayer ? PlayerColorHex : EnemyColorHex;
                    plainText = string.Format(
                        CultureInfo.InvariantCulture,
                        "— Turn {0}: {1} —",
                        turn.TurnNumber,
                        isPlayer ? "Your Turn" : "Enemy Turn");
                    return true;
                }

                case CardPlayedEvent played:
                {
                    bool isPlayer = played.PlayerId == localPlayerSlot;
                    colorHex = isPlayer ? PlayerColorHex : EnemyColorHex;
                    string cardName = ResolveCardName(readOnlyState, played.CardId, played.CardInstanceId);
                    plainText = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} played {1} ({2} Mana).",
                        isPlayer ? "You" : "Enemy",
                        cardName,
                        played.ManaPaid);
                    return true;
                }

                case AttackDeclaredEvent atk:
                {
                    bool isPlayer = atk.AttackerPlayerId == localPlayerSlot;
                    colorHex = isPlayer ? PlayerColorHex : EnemyColorHex;
                    string attackerName = ResolveInstanceName(readOnlyState, atk.AttackerInstanceId, "Unit");
                    string targetLabel = atk.TargetInstanceId == PlayerAction.NoTarget
                        ? (atk.TargetPlayerId == localPlayerSlot ? "Your Leader" : "Enemy Leader")
                        : ResolveInstanceName(readOnlyState, atk.TargetInstanceId, "Unit");
                    plainText = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} attacks {1}.",
                        attackerName,
                        targetLabel);
                    return true;
                }

                case UnitDamagedEvent dmg:
                {
                    CardInstance targetInst = readOnlyState != null ? readOnlyState.FindCardByInstanceId(dmg.TargetInstanceId) : null;
                    bool targetIsPlayer = targetInst != null && targetInst.OwnerPlayerId == localPlayerSlot;
                    colorHex = targetInst == null ? NeutralColorHex : (targetIsPlayer ? EnemyColorHex : PlayerColorHex);
                    string targetName = targetInst != null ? targetInst.Definition.CardName : "Unit #" + dmg.TargetInstanceId.ToString(CultureInfo.InvariantCulture);
                    if (dmg.BlockedByBarrier)
                    {
                        plainText = string.Format(
                            CultureInfo.InvariantCulture,
                            "{0}'s Barrier blocked {1} damage!",
                            targetName,
                            dmg.AttemptedDamage);
                    }
                    else
                    {
                        plainText = string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} takes {1} damage ({2} HP left).",
                            targetName,
                            dmg.ActualDamage,
                            dmg.RemainingHealth);
                    }

                    return true;
                }

                case LeaderDamagedEvent ld:
                {
                    bool targetIsPlayer = ld.TargetPlayerId == localPlayerSlot;
                    colorHex = targetIsPlayer ? EnemyColorHex : PlayerColorHex;
                    plainText = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} takes {1} damage ({2} HP).",
                        targetIsPlayer ? "Your Leader" : "Enemy Leader",
                        ld.Damage,
                        ld.NewLeaderHealth);
                    return true;
                }

                case LeaderHealedEvent lh:
                {
                    bool targetIsPlayer = lh.TargetPlayerId == localPlayerSlot;
                    colorHex = targetIsPlayer ? PlayerColorHex : EnemyColorHex;
                    plainText = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} healed +{1} ({2} HP).",
                        targetIsPlayer ? "Your Leader" : "Enemy Leader",
                        lh.ActualHeal,
                        lh.NewLeaderHealth);
                    return true;
                }

                case UnitHealedEvent uh:
                {
                    CardInstance targetInst = readOnlyState != null ? readOnlyState.FindCardByInstanceId(uh.TargetInstanceId) : null;
                    bool isPlayer = targetInst != null && targetInst.OwnerPlayerId == localPlayerSlot;
                    colorHex = targetInst == null ? NeutralColorHex : (isPlayer ? PlayerColorHex : EnemyColorHex);
                    string targetName = targetInst != null ? targetInst.Definition.CardName : "Unit";
                    plainText = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} healed +{1} ({2} HP).",
                        targetName,
                        uh.ActualHeal,
                        uh.NewHealth);
                    return true;
                }

                case UnitEvolvedEvent evo:
                {
                    bool isPlayer = evo.PlayerId == localPlayerSlot;
                    colorHex = isPlayer ? PlayerColorHex : EnemyColorHex;
                    string cardName = ResolveCardName(readOnlyState, evo.CardId, evo.UnitInstanceId);
                    plainText = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} {1}Evolved {2} ({3}/{4}).",
                        isPlayer ? "You" : "Enemy",
                        evo.IsManual ? string.Empty : "FREE-",
                        cardName,
                        evo.NewAttack,
                        evo.NewHealth);
                    return true;
                }

                case BarrierBrokenEvent bb:
                {
                    string unitName = ResolveInstanceName(readOnlyState, bb.UnitInstanceId, "Unit");
                    colorHex = NeutralColorHex;
                    plainText = unitName + "'s Barrier shattered.";
                    return true;
                }

                case CardDestroyedEvent dead:
                {
                    bool isPlayer = dead.OwnerPlayerId == localPlayerSlot;
                    colorHex = isPlayer ? EnemyColorHex : PlayerColorHex;
                    string cardName = ResolveCardName(readOnlyState, dead.CardId, dead.CardInstanceId);
                    plainText = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} ({1}) destroyed ({2}).",
                        cardName,
                        isPlayer ? "Yours" : "Enemy",
                        dead.Reason);
                    return true;
                }

                case MatchEndedEvent ended:
                {
                    bool localWon =
                        (ended.Result == MatchResult.Player1Win && localPlayerSlot == 0) ||
                        (ended.Result == MatchResult.Player2Win && localPlayerSlot == 1);
                    colorHex = localWon ? PlayerColorHex : EnemyColorHex;
                    plainText = string.Format(
                        CultureInfo.InvariantCulture,
                        "Match Ended: {0} ({1}).",
                        localWon ? "Victory" : (ended.Result == MatchResult.Draw ? "Draw" : "Defeat"),
                        ended.Reason);
                    return true;
                }

                default:
                    return false;
            }
        }

        private void RebuildBodyText()
        {
            if (_logBodyText == null)
            {
                return;
            }

            _logBodyText.supportRichText = true;
            var sb = new StringBuilder(_richEntries.Count * 48);
            for (int i = 0; i < _richEntries.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append('\n');
                }

                sb.Append(_richEntries[i]);
            }

            _logBodyText.text = sb.ToString();
        }

        private void RefreshToggleLabel()
        {
            if (_toggleButtonLabel != null)
            {
                _toggleButtonLabel.text = _isExpanded
                    ? "HIDE LOG"
                    : "LOG (" + _plainEntries.Count.ToString(CultureInfo.InvariantCulture) + ")";
            }
        }

        private void ScrollToBottom()
        {
            if (_scrollRect != null)
            {
                Canvas.ForceUpdateCanvases();
                _scrollRect.verticalNormalizedPosition = 0f;
            }
        }

        private void HandleToggleClicked()
        {
            AudioManager.Instance?.PlayButtonClick();
            ToggleExpanded();
        }

        private static string ResolveCardName(GameState state, string cardId, int instanceId)
        {
            if (state != null)
            {
                if (state.CardDatabase != null && !string.IsNullOrEmpty(cardId) && state.CardDatabase.TryGetCard(cardId, out CardData def))
                {
                    return def.CardName;
                }

                CardInstance inst = state.FindCardByInstanceId(instanceId);
                if (inst != null)
                {
                    return inst.Definition.CardName;
                }
            }

            return !string.IsNullOrEmpty(cardId) ? cardId : "Card #" + instanceId.ToString(CultureInfo.InvariantCulture);
        }

        private static string ResolveInstanceName(GameState state, int instanceId, string fallbackPrefix)
        {
            if (state != null)
            {
                CardInstance inst = state.FindCardByInstanceId(instanceId);
                if (inst != null)
                {
                    return inst.Definition.CardName;
                }
            }

            return fallbackPrefix + " #" + instanceId.ToString(CultureInfo.InvariantCulture);
        }
    }
}
