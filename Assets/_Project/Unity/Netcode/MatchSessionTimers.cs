using System;

namespace Aethercrown.Unity.Netcode
{
    /// <summary>
    /// Immutable integer-millisecond timing configuration for a 1v1 PvP match.
    /// </summary>
    public sealed class MatchTimerConfig
    {
        /// <summary>Total time allowed for a single player's MainPhase turn (ms; 0 = disabled).</summary>
        public int TurnDurationMs { get; }

        /// <summary>Maximum inactivity window between actions during MainPhase (ms; 0 = disabled).</summary>
        public int ActionInactivityTimeoutMs { get; }

        /// <summary>Grace window allowed for a disconnected peer to reconnect before automatic forfeit (ms; 0 = immediate forfeit).</summary>
        public int DisconnectGraceDurationMs { get; }

        /// <summary>Default Ranked 1v1 PvP timer profile (75s turn, 30s action inactivity, 60s reconnect grace).</summary>
        public static readonly MatchTimerConfig DefaultRanked = new MatchTimerConfig(75000, 30000, 60000);

        /// <summary>Default Casual 1v1 PvP timer profile (90s turn, 45s action inactivity, 60s reconnect grace).</summary>
        public static readonly MatchTimerConfig DefaultCasual = new MatchTimerConfig(90000, 45000, 60000);

        /// <summary>
        /// Initializes a new <see cref="MatchTimerConfig"/>.
        /// </summary>
        public MatchTimerConfig(int turnDurationMs, int actionInactivityTimeoutMs, int disconnectGraceDurationMs)
        {
            TurnDurationMs = turnDurationMs < 0 ? 0 : turnDurationMs;
            ActionInactivityTimeoutMs = actionInactivityTimeoutMs < 0 ? 0 : actionInactivityTimeoutMs;
            DisconnectGraceDurationMs = disconnectGraceDurationMs < 0 ? 0 : disconnectGraceDurationMs;
        }
    }

    /// <summary>
    /// Outcome produced by advancing <see cref="MatchSessionTimers"/> by an integer millisecond step.
    /// </summary>
    public readonly struct MatchTimerTickResult
    {
        /// <summary>Gets whether the active player's turn timer expired.</summary>
        public bool TurnTimerExpired { get; }

        /// <summary>Gets whether the active player's per-action inactivity timer expired.</summary>
        public bool ActionTimerExpired { get; }

        /// <summary>Gets whether Player 0's disconnect grace window expired (triggering forfeit).</summary>
        public bool Player0DisconnectGraceExpired { get; }

        /// <summary>Gets whether Player 1's disconnect grace window expired (triggering forfeit).</summary>
        public bool Player1DisconnectGraceExpired { get; }

        /// <summary>Initializes a new <see cref="MatchTimerTickResult"/>.</summary>
        public MatchTimerTickResult(
            bool turnTimerExpired,
            bool actionTimerExpired,
            bool player0DisconnectGraceExpired,
            bool player1DisconnectGraceExpired)
        {
            TurnTimerExpired = turnTimerExpired;
            ActionTimerExpired = actionTimerExpired;
            Player0DisconnectGraceExpired = player0DisconnectGraceExpired;
            Player1DisconnectGraceExpired = player1DisconnectGraceExpired;
        }
    }

    /// <summary>
    /// Deterministic integer-millisecond tracker for turn clocks, per-action inactivity timers,
    /// and per-player disconnect/reconnect grace periods.
    /// </summary>
    public sealed class MatchSessionTimers
    {
        private readonly bool[] _isPeerDisconnected = new bool[2];
        private readonly int[] _disconnectGraceRemainingMs = new int[2];

        /// <summary>Gets the active timer configuration.</summary>
        public MatchTimerConfig Config { get; }

        /// <summary>Gets remaining milliseconds on the active player's turn clock.</summary>
        public int TurnRemainingMs { get; private set; }

        /// <summary>Gets remaining milliseconds on the active player's per-action inactivity clock.</summary>
        public int ActionRemainingMs { get; private set; }

        /// <summary>Initializes a new <see cref="MatchSessionTimers"/>.</summary>
        public MatchSessionTimers(MatchTimerConfig config = null)
        {
            Config = config ?? MatchTimerConfig.DefaultRanked;
            ResetForNewTurn();
        }

        /// <summary>Returns true if <paramref name="playerSlot"/> is currently marked disconnected.</summary>
        public bool IsPeerDisconnected(int playerSlot)
        {
            ValidateSlot(playerSlot);
            return _isPeerDisconnected[playerSlot];
        }

        /// <summary>Gets the remaining reconnect grace time in milliseconds for <paramref name="playerSlot"/>.</summary>
        public int GetDisconnectGraceRemainingMs(int playerSlot)
        {
            ValidateSlot(playerSlot);
            return _disconnectGraceRemainingMs[playerSlot];
        }

        /// <summary>Resets both Turn and Action timers when a new turn begins.</summary>
        public void ResetForNewTurn()
        {
            TurnRemainingMs = Config.TurnDurationMs;
            ActionRemainingMs = Config.ActionInactivityTimeoutMs;
        }

        /// <summary>Resets the per-action inactivity timer when the active player performs a legal action.</summary>
        public void ResetActionTimer()
        {
            ActionRemainingMs = Config.ActionInactivityTimeoutMs;
        }

        /// <summary>Starts the disconnect grace countdown for <paramref name="playerSlot"/>.</summary>
        public void NotifyPeerDisconnected(int playerSlot)
        {
            ValidateSlot(playerSlot);
            if (!_isPeerDisconnected[playerSlot])
            {
                _isPeerDisconnected[playerSlot] = true;
                _disconnectGraceRemainingMs[playerSlot] = Config.DisconnectGraceDurationMs;
            }
        }

        /// <summary>Cancels the disconnect grace countdown when <paramref name="playerSlot"/> reconnects.</summary>
        public void NotifyPeerReconnected(int playerSlot)
        {
            ValidateSlot(playerSlot);
            _isPeerDisconnected[playerSlot] = false;
            _disconnectGraceRemainingMs[playerSlot] = 0;
        }

        /// <summary>
        /// Advances active turn/action clocks (when <paramref name="isMainPhase"/> is true) and any active
        /// disconnect grace timers by <paramref name="deltaMs"/> milliseconds.
        /// </summary>
        public MatchTimerTickResult Tick(int deltaMs, bool isMainPhase)
        {
            if (deltaMs <= 0)
            {
                return default;
            }

            bool turnExpired = false;
            bool actionExpired = false;

            if (isMainPhase)
            {
                if (Config.TurnDurationMs > 0)
                {
                    TurnRemainingMs -= deltaMs;
                    if (TurnRemainingMs <= 0)
                    {
                        TurnRemainingMs = 0;
                        turnExpired = true;
                    }
                }

                if (Config.ActionInactivityTimeoutMs > 0)
                {
                    ActionRemainingMs -= deltaMs;
                    if (ActionRemainingMs <= 0)
                    {
                        ActionRemainingMs = 0;
                        actionExpired = true;
                    }
                }
            }

            bool p0GraceExpired = TickDisconnectGrace(0, deltaMs);
            bool p1GraceExpired = TickDisconnectGrace(1, deltaMs);

            return new MatchTimerTickResult(turnExpired, actionExpired, p0GraceExpired, p1GraceExpired);
        }

        private bool TickDisconnectGrace(int slot, int deltaMs)
        {
            if (!_isPeerDisconnected[slot])
            {
                return false;
            }

            _disconnectGraceRemainingMs[slot] -= deltaMs;
            if (_disconnectGraceRemainingMs[slot] <= 0)
            {
                _disconnectGraceRemainingMs[slot] = 0;
                return true;
            }

            return false;
        }

        private static void ValidateSlot(int slot)
        {
            if (slot != 0 && slot != 1)
            {
                throw new ArgumentOutOfRangeException(nameof(slot), "PlayerSlot must be 0 or 1.");
            }
        }
    }
}
