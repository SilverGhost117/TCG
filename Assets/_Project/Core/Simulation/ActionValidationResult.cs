using System.Globalization;

namespace Aethercrown.Core.Simulation
{
    /// <summary>
    /// Typed rejection codes emitted by <see cref="Rules.TurnPhaseMachine.ValidateAction"/>.
    /// </summary>
    public enum ActionValidationErrorCode
    {
        /// <summary>Action is legal.</summary>
        None = 0,

        /// <summary>Action object was null or unrecognized.</summary>
        InvalidAction = 1,

        /// <summary>PlayerId was not 0 or 1.</summary>
        InvalidPlayerId = 2,

        /// <summary>Match has already ended.</summary>
        MatchAlreadyEnded = 3,

        /// <summary>Action is not legal during the current TurnPhase.</summary>
        InvalidPhase = 4,

        /// <summary>Only the active player may submit this action.</summary>
        NotActivePlayer = 5,

        /// <summary>Player already submitted their opening mulligan.</summary>
        MulliganAlreadySubmitted = 6,

        /// <summary>Mulligan selection contained duplicates or cards not in hand.</summary>
        InvalidMulliganSelection = 7,

        /// <summary>Specified card was not found in the player's hand.</summary>
        CardNotInHand = 8,

        /// <summary>Player does not have enough CurrentMana to play the card.</summary>
        InsufficientMana = 9,

        /// <summary>Battlefield already has all 5 slots occupied.</summary>
        BoardFull = 10,

        /// <summary>Specified unit was not found on the player's board or is not a Unit.</summary>
        UnitNotOnBoard = 11,

        /// <summary>Unit has already been evolved.</summary>
        AlreadyEvolved = 12,

        /// <summary>Manual Evolution is not yet unlocked on this turn.</summary>
        EvolutionLocked = 13,

        /// <summary>Player has 0 Evolution Points remaining.</summary>
        InsufficientEP = 14,

        /// <summary>Player already used their 1 manual Evolution this turn.</summary>
        ManualEvolveAlreadyUsed = 15,

        /// <summary>Unit has already used all of its attacks this turn.</summary>
        NoAttacksRemaining = 16,

        /// <summary>Unit has Summoning Sickness and lacks Rush or Haste.</summary>
        CannotAttackSummoningSick = 17,

        /// <summary>Unit was summoned this turn with Rush (without Haste) and cannot attack the enemy Leader.</summary>
        CannotAttackLeaderWithRushOnly = 18,

        /// <summary>An enemy Unit with Ward must be attacked first.</summary>
        MustAttackWard = 19,

        /// <summary>Target enemy Unit has Stealth and cannot be targeted.</summary>
        TargetHasStealth = 20,

        /// <summary>Specified attack target does not exist on the opponent's board or is not a Unit.</summary>
        InvalidAttackTarget = 21
    }

    /// <summary>
    /// Immutable structured outcome of validating a <see cref="PlayerAction"/>.
    /// </summary>
    public sealed class ActionValidationResult
    {
        private static readonly ActionValidationResult ValidInstance =
            new ActionValidationResult(true, ActionValidationErrorCode.None, string.Empty);

        /// <summary>Gets whether the action is legal to execute.</summary>
        public bool IsValid { get; }

        /// <summary>Gets the typed error code (None when valid).</summary>
        public ActionValidationErrorCode ErrorCode { get; }

        /// <summary>Gets the human-readable explanation when invalid.</summary>
        public string Reason { get; }

        private ActionValidationResult(bool isValid, ActionValidationErrorCode errorCode, string reason)
        {
            IsValid = isValid;
            ErrorCode = errorCode;
            Reason = reason ?? string.Empty;
        }

        /// <summary>Returns the singleton valid result.</summary>
        public static ActionValidationResult Valid() => ValidInstance;

        /// <summary>Creates an invalid result with the given error code and message.</summary>
        public static ActionValidationResult Invalid(ActionValidationErrorCode errorCode, string reason)
        {
            return new ActionValidationResult(false, errorCode, reason);
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return IsValid
                ? "Valid"
                : string.Format(CultureInfo.InvariantCulture, "Invalid [{0}]: {1}", ErrorCode, Reason);
        }
    }
}
