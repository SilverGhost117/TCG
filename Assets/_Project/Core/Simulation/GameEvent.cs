using System;
using System.Collections.Generic;
using System.Globalization;

namespace Aethercrown.Core.Simulation
{
    /// <summary>
    /// Discriminator enum for all typed <see cref="GameEvent"/> notifications emitted by Aethercrown.Core.
    /// </summary>
    public enum GameEventType
    {
        MatchStarted = 0,
        TurnStarted = 1,
        PhaseChanged = 2,
        ManaChanged = 3,
        EvolutionPointsChanged = 4,
        SoulChanged = 5,
        CardDrawn = 6,
        CardBurned = 7,
        CardDiscarded = 8,
        MulliganResolved = 9,
        CardPlayed = 10,
        CardSummoned = 11,
        SummonFizzled = 12,
        UnitEvolved = 13,
        AttackDeclared = 14,
        UnitDamaged = 15,
        LeaderDamaged = 16,
        LeaderHealed = 17,
        UnitHealed = 18,
        UnitStatsChanged = 19,
        BarrierBroken = 20,
        StealthBroken = 21,
        RelicCountdownTicked = 22,
        CardBounced = 23,
        CardAttuned = 24,
        CardDestroyed = 25,
        EffectCommandResolved = 26,
        TriggerDepthCapReached = 27,
        EmptyDeckLoss = 28,
        MatchEnded = 29
    }

    /// <summary>
    /// Immutable base type for all match events emitted by Aethercrown.Core and consumed by Aethercrown.Unity.
    /// Uses pure C# 9.0 classes (no init-only record setters) for full .NET Standard 2.1 / Unity compatibility.
    /// </summary>
    public abstract class GameEvent
    {
        /// <summary>Gets the typed discriminator for this event.</summary>
        public GameEventType EventType { get; }

        /// <summary>Initializes the event discriminator.</summary>
        protected GameEvent(GameEventType eventType)
        {
            EventType = eventType;
        }
    }

    /// <summary>Emitted when a match is initialized with its deterministic seed and turn order.</summary>
    public sealed class MatchStartedEvent : GameEvent
    {
        public ulong MatchSeed { get; }
        public int FirstPlayerId { get; }

        public MatchStartedEvent(ulong matchSeed, int firstPlayerId)
            : base(GameEventType.MatchStarted)
        {
            MatchSeed = matchSeed;
            FirstPlayerId = firstPlayerId;
        }
    }

    /// <summary>Emitted at the start of a player's turn.</summary>
    public sealed class TurnStartedEvent : GameEvent
    {
        public int PlayerId { get; }
        public int TurnNumber { get; }
        public int GlobalTurnCount { get; }

        public TurnStartedEvent(int playerId, int turnNumber, int globalTurnCount)
            : base(GameEventType.TurnStarted)
        {
            PlayerId = playerId;
            TurnNumber = turnNumber;
            GlobalTurnCount = globalTurnCount;
        }
    }

    /// <summary>Emitted whenever the TurnPhaseMachine enters a new phase.</summary>
    public sealed class PhaseChangedEvent : GameEvent
    {
        public int ActivePlayerId { get; }
        public TurnPhase Phase { get; }

        public PhaseChangedEvent(int activePlayerId, TurnPhase phase)
            : base(GameEventType.PhaseChanged)
        {
            ActivePlayerId = activePlayerId;
            Phase = phase;
        }
    }

    /// <summary>Emitted when a player's CurrentMana or MaxMana changes.</summary>
    public sealed class ManaChangedEvent : GameEvent
    {
        public int PlayerId { get; }
        public int CurrentMana { get; }
        public int MaxMana { get; }

        public ManaChangedEvent(int playerId, int currentMana, int maxMana)
            : base(GameEventType.ManaChanged)
        {
            PlayerId = playerId;
            CurrentMana = currentMana;
            MaxMana = maxMana;
        }
    }

    /// <summary>Emitted when a player's Evolution Points change.</summary>
    public sealed class EvolutionPointsChangedEvent : GameEvent
    {
        public int PlayerId { get; }
        public int CurrentEP { get; }
        public int MaxEP { get; }

        public EvolutionPointsChangedEvent(int playerId, int currentEP, int maxEP)
            : base(GameEventType.EvolutionPointsChanged)
        {
            PlayerId = playerId;
            CurrentEP = currentEP;
            MaxEP = maxEP;
        }
    }

    /// <summary>Emitted when a player's SoulCount changes.</summary>
    public sealed class SoulChangedEvent : GameEvent
    {
        public int PlayerId { get; }
        public int SoulCount { get; }
        public int Delta { get; }

        public SoulChangedEvent(int playerId, int soulCount, int delta)
            : base(GameEventType.SoulChanged)
        {
            PlayerId = playerId;
            SoulCount = soulCount;
            Delta = delta;
        }
    }

    /// <summary>Emitted when a card is drawn from Deck into Hand.</summary>
    public sealed class CardDrawnEvent : GameEvent
    {
        public int PlayerId { get; }
        public int CardInstanceId { get; }
        public string CardId { get; }

        public CardDrawnEvent(int playerId, int cardInstanceId, string cardId)
            : base(GameEventType.CardDrawn)
        {
            PlayerId = playerId;
            CardInstanceId = cardInstanceId;
            CardId = cardId ?? string.Empty;
        }
    }

    /// <summary>Emitted when a card overflows the 9-card Hand cap and is burned directly to Graveyard.</summary>
    public sealed class CardBurnedEvent : GameEvent
    {
        public int PlayerId { get; }
        public int CardInstanceId { get; }
        public string CardId { get; }
        public string Reason { get; }

        public CardBurnedEvent(int playerId, int cardInstanceId, string cardId, string reason)
            : base(GameEventType.CardBurned)
        {
            PlayerId = playerId;
            CardInstanceId = cardInstanceId;
            CardId = cardId ?? string.Empty;
            Reason = reason ?? string.Empty;
        }
    }

    /// <summary>Emitted when a card is discarded from Hand to Graveyard.</summary>
    public sealed class CardDiscardedEvent : GameEvent
    {
        public int PlayerId { get; }
        public int CardInstanceId { get; }
        public string CardId { get; }

        public CardDiscardedEvent(int playerId, int cardInstanceId, string cardId)
            : base(GameEventType.CardDiscarded)
        {
            PlayerId = playerId;
            CardInstanceId = cardInstanceId;
            CardId = cardId ?? string.Empty;
        }
    }

    /// <summary>Emitted when a player's opening mulligan replacements are resolved.</summary>
    public sealed class MulliganResolvedEvent : GameEvent
    {
        public int PlayerId { get; }
        public IReadOnlyList<int> ReplacedInstanceIds { get; }
        public IReadOnlyList<int> DrawnInstanceIds { get; }

        public MulliganResolvedEvent(int playerId, int[] replacedInstanceIds, int[] drawnInstanceIds)
            : base(GameEventType.MulliganResolved)
        {
            PlayerId = playerId;
            ReplacedInstanceIds = Array.AsReadOnly(replacedInstanceIds ?? Array.Empty<int>());
            DrawnInstanceIds = Array.AsReadOnly(drawnInstanceIds ?? Array.Empty<int>());
        }
    }

    /// <summary>Emitted when a player plays a card from Hand.</summary>
    public sealed class CardPlayedEvent : GameEvent
    {
        public int PlayerId { get; }
        public int CardInstanceId { get; }
        public string CardId { get; }
        public int ManaPaid { get; }
        public int BoardSlotIndex { get; }

        public CardPlayedEvent(int playerId, int cardInstanceId, string cardId, int manaPaid, int boardSlotIndex)
            : base(GameEventType.CardPlayed)
        {
            PlayerId = playerId;
            CardInstanceId = cardInstanceId;
            CardId = cardId ?? string.Empty;
            ManaPaid = manaPaid;
            BoardSlotIndex = boardSlotIndex;
        }
    }

    /// <summary>Emitted when a Unit or Relic enters a Board slot.</summary>
    public sealed class CardSummonedEvent : GameEvent
    {
        public int PlayerId { get; }
        public int CardInstanceId { get; }
        public string CardId { get; }
        public int BoardSlotIndex { get; }

        public CardSummonedEvent(int playerId, int cardInstanceId, string cardId, int boardSlotIndex)
            : base(GameEventType.CardSummoned)
        {
            PlayerId = playerId;
            CardInstanceId = cardInstanceId;
            CardId = cardId ?? string.Empty;
            BoardSlotIndex = boardSlotIndex;
        }
    }

    /// <summary>Emitted when an effect summon overflows the 5-slot Board cap and fizzles/banishes.</summary>
    public sealed class SummonFizzledEvent : GameEvent
    {
        public int PlayerId { get; }
        public string CardId { get; }

        public SummonFizzledEvent(int playerId, string cardId)
            : base(GameEventType.SummonFizzled)
        {
            PlayerId = playerId;
            CardId = cardId ?? string.Empty;
        }
    }

    /// <summary>Emitted when a Unit evolves (either manually via EP or via a free Auto-Evolution effect).</summary>
    public sealed class UnitEvolvedEvent : GameEvent
    {
        public int PlayerId { get; }
        public int UnitInstanceId { get; }
        public string CardId { get; }
        public bool IsManual { get; }
        public int NewAttack { get; }
        public int NewHealth { get; }
        public int NewMaxHealth { get; }
        public KeywordMask ActiveKeywords { get; }

        public UnitEvolvedEvent(
            int playerId,
            int unitInstanceId,
            string cardId,
            bool isManual,
            int newAttack,
            int newHealth,
            int newMaxHealth,
            KeywordMask activeKeywords)
            : base(GameEventType.UnitEvolved)
        {
            PlayerId = playerId;
            UnitInstanceId = unitInstanceId;
            CardId = cardId ?? string.Empty;
            IsManual = isManual;
            NewAttack = newAttack;
            NewHealth = newHealth;
            NewMaxHealth = newMaxHealth;
            ActiveKeywords = activeKeywords;
        }
    }

    /// <summary>Emitted when an allied Unit declares an attack against an enemy Unit or Leader (-1).</summary>
    public sealed class AttackDeclaredEvent : GameEvent
    {
        public int AttackerPlayerId { get; }
        public int AttackerInstanceId { get; }
        public int TargetPlayerId { get; }
        public int TargetInstanceId { get; }

        public AttackDeclaredEvent(int attackerPlayerId, int attackerInstanceId, int targetPlayerId, int targetInstanceId)
            : base(GameEventType.AttackDeclared)
        {
            AttackerPlayerId = attackerPlayerId;
            AttackerInstanceId = attackerInstanceId;
            TargetPlayerId = targetPlayerId;
            TargetInstanceId = targetInstanceId;
        }
    }

    /// <summary>Emitted when combat or effect damage is applied to a Unit.</summary>
    public sealed class UnitDamagedEvent : GameEvent
    {
        public int SourceInstanceId { get; }
        public int TargetInstanceId { get; }
        public int AttemptedDamage { get; }
        public int ActualDamage { get; }
        public bool BlockedByBarrier { get; }
        public bool IsCombatDamage { get; }
        public int RemainingHealth { get; }

        public UnitDamagedEvent(
            int sourceInstanceId,
            int targetInstanceId,
            int attemptedDamage,
            int actualDamage,
            bool blockedByBarrier,
            bool isCombatDamage,
            int remainingHealth)
            : base(GameEventType.UnitDamaged)
        {
            SourceInstanceId = sourceInstanceId;
            TargetInstanceId = targetInstanceId;
            AttemptedDamage = attemptedDamage;
            ActualDamage = actualDamage;
            BlockedByBarrier = blockedByBarrier;
            IsCombatDamage = isCombatDamage;
            RemainingHealth = remainingHealth;
        }
    }

    /// <summary>Emitted when damage is dealt to a Leader.</summary>
    public sealed class LeaderDamagedEvent : GameEvent
    {
        public int SourceInstanceId { get; }
        public int TargetPlayerId { get; }
        public int Damage { get; }
        public int NewLeaderHealth { get; }

        public LeaderDamagedEvent(int sourceInstanceId, int targetPlayerId, int damage, int newLeaderHealth)
            : base(GameEventType.LeaderDamaged)
        {
            SourceInstanceId = sourceInstanceId;
            TargetPlayerId = targetPlayerId;
            Damage = damage;
            NewLeaderHealth = newLeaderHealth;
        }
    }

    /// <summary>Emitted when a Leader is healed.</summary>
    public sealed class LeaderHealedEvent : GameEvent
    {
        public int SourceInstanceId { get; }
        public int TargetPlayerId { get; }
        public int RequestedHeal { get; }
        public int ActualHeal { get; }
        public int NewLeaderHealth { get; }

        public LeaderHealedEvent(int sourceInstanceId, int targetPlayerId, int requestedHeal, int actualHeal, int newLeaderHealth)
            : base(GameEventType.LeaderHealed)
        {
            SourceInstanceId = sourceInstanceId;
            TargetPlayerId = targetPlayerId;
            RequestedHeal = requestedHeal;
            ActualHeal = actualHeal;
            NewLeaderHealth = newLeaderHealth;
        }
    }

    /// <summary>Emitted when a Unit is healed.</summary>
    public sealed class UnitHealedEvent : GameEvent
    {
        public int SourceInstanceId { get; }
        public int TargetInstanceId { get; }
        public int RequestedHeal { get; }
        public int ActualHeal { get; }
        public int NewHealth { get; }

        public UnitHealedEvent(int sourceInstanceId, int targetInstanceId, int requestedHeal, int actualHeal, int newHealth)
            : base(GameEventType.UnitHealed)
        {
            SourceInstanceId = sourceInstanceId;
            TargetInstanceId = targetInstanceId;
            RequestedHeal = requestedHeal;
            ActualHeal = actualHeal;
            NewHealth = newHealth;
        }
    }

    /// <summary>Emitted when a Unit's Attack or Health stats are modified by an effect.</summary>
    public sealed class UnitStatsChangedEvent : GameEvent
    {
        public int SourceInstanceId { get; }
        public int TargetInstanceId { get; }
        public int AttackDelta { get; }
        public int HealthDelta { get; }
        public int NewAttack { get; }
        public int NewHealth { get; }
        public int NewMaxHealth { get; }

        public UnitStatsChangedEvent(
            int sourceInstanceId,
            int targetInstanceId,
            int attackDelta,
            int healthDelta,
            int newAttack,
            int newHealth,
            int newMaxHealth)
            : base(GameEventType.UnitStatsChanged)
        {
            SourceInstanceId = sourceInstanceId;
            TargetInstanceId = targetInstanceId;
            AttackDelta = attackDelta;
            HealthDelta = healthDelta;
            NewAttack = newAttack;
            NewHealth = newHealth;
            NewMaxHealth = newMaxHealth;
        }
    }

    /// <summary>Emitted when Barrier absorbs a damage instance and is removed.</summary>
    public sealed class BarrierBrokenEvent : GameEvent
    {
        public int UnitInstanceId { get; }

        public BarrierBrokenEvent(int unitInstanceId)
            : base(GameEventType.BarrierBroken)
        {
            UnitInstanceId = unitInstanceId;
        }
    }

    /// <summary>Emitted when a Unit loses Stealth after attacking or dealing damage.</summary>
    public sealed class StealthBrokenEvent : GameEvent
    {
        public int UnitInstanceId { get; }

        public StealthBrokenEvent(int unitInstanceId)
            : base(GameEventType.StealthBroken)
        {
            UnitInstanceId = unitInstanceId;
        }
    }

    /// <summary>Emitted when a Countdown Relic decrements by 1 at TurnStartPhase.</summary>
    public sealed class RelicCountdownTickedEvent : GameEvent
    {
        public int RelicInstanceId { get; }
        public int RemainingCountdown { get; }

        public RelicCountdownTickedEvent(int relicInstanceId, int remainingCountdown)
            : base(GameEventType.RelicCountdownTicked)
        {
            RelicInstanceId = relicInstanceId;
            RemainingCountdown = remainingCountdown;
        }
    }

    /// <summary>Emitted when a Unit is bounced from Board back to Hand (or burned if Hand is full).</summary>
    public sealed class CardBouncedEvent : GameEvent
    {
        public int OwnerPlayerId { get; }
        public int CardInstanceId { get; }
        public bool BurnedByFullHand { get; }

        public CardBouncedEvent(int ownerPlayerId, int cardInstanceId, bool burnedByFullHand)
            : base(GameEventType.CardBounced)
        {
            OwnerPlayerId = ownerPlayerId;
            CardInstanceId = cardInstanceId;
            BurnedByFullHand = burnedByFullHand;
        }
    }

    /// <summary>Emitted when an Attune card in Hand gains Attune charges and reduces its ManaCost.</summary>
    public sealed class CardAttunedEvent : GameEvent
    {
        public int OwnerPlayerId { get; }
        public int CardInstanceId { get; }
        public int ChargesAdded { get; }
        public int TotalCharges { get; }
        public int NewManaCost { get; }

        public CardAttunedEvent(int ownerPlayerId, int cardInstanceId, int chargesAdded, int totalCharges, int newManaCost)
            : base(GameEventType.CardAttuned)
        {
            OwnerPlayerId = ownerPlayerId;
            CardInstanceId = cardInstanceId;
            ChargesAdded = chargesAdded;
            TotalCharges = totalCharges;
            NewManaCost = newManaCost;
        }
    }

    /// <summary>Emitted when a Unit or Relic leaves the Board into Graveyard.</summary>
    public sealed class CardDestroyedEvent : GameEvent
    {
        public int OwnerPlayerId { get; }
        public int CardInstanceId { get; }
        public string CardId { get; }
        public int BoardSlotIndex { get; }
        public string Reason { get; }

        public CardDestroyedEvent(int ownerPlayerId, int cardInstanceId, string cardId, int boardSlotIndex, string reason)
            : base(GameEventType.CardDestroyed)
        {
            OwnerPlayerId = ownerPlayerId;
            CardInstanceId = cardInstanceId;
            CardId = cardId ?? string.Empty;
            BoardSlotIndex = boardSlotIndex;
            Reason = reason ?? string.Empty;
        }
    }

    /// <summary>
    /// Deterministic resolution outcome for optional/modal <c>SpendSoul(X)</c> Soulcraft gates.
    /// </summary>
    public enum SpendSoulOutcome
    {
        /// <summary>Command is not a SpendSoul gate.</summary>
        NotApplicable = 0,

        /// <summary>Player/bot elected to pay Souls and had sufficient SoulCount.</summary>
        Accepted = 1,

        /// <summary>Player/bot explicitly declined optional Soulcraft to bank Souls.</summary>
        Declined = 2,

        /// <summary>Player/bot elected to pay Souls (or auto-confirmed), but SoulCount was insufficient.</summary>
        Unaffordable = 3
    }

    /// <summary>
    /// Emitted for every executed DSL command, including exact requested and deterministically resolved target IDs
    /// and optional <c>SpendSoul</c> decisions so replays and network logs remain 1:1 with GameState (Spec Fix 2).
    /// </summary>
    public sealed class EffectCommandResolvedEvent : GameEvent
    {
        public int SourceInstanceId { get; }
        public int OwnerPlayerId { get; }
        public string CommandName { get; }
        public int RequestedTargetInstanceId { get; }
        public int ResolvedTargetInstanceId { get; }
        public bool UsedFallbackTarget { get; }
        public bool GatePassed { get; }
        public SpendSoulOutcome SpendSoulOutcome { get; }
        public int SoulCost { get; }

        public EffectCommandResolvedEvent(
            int sourceInstanceId,
            int ownerPlayerId,
            string commandName,
            int requestedTargetInstanceId,
            int resolvedTargetInstanceId,
            bool usedFallbackTarget,
            bool gatePassed)
            : this(
                sourceInstanceId,
                ownerPlayerId,
                commandName,
                requestedTargetInstanceId,
                resolvedTargetInstanceId,
                usedFallbackTarget,
                gatePassed,
                SpendSoulOutcome.NotApplicable,
                0)
        {
        }

        public EffectCommandResolvedEvent(
            int sourceInstanceId,
            int ownerPlayerId,
            string commandName,
            int requestedTargetInstanceId,
            int resolvedTargetInstanceId,
            bool usedFallbackTarget,
            bool gatePassed,
            SpendSoulOutcome spendSoulOutcome,
            int soulCost)
            : base(GameEventType.EffectCommandResolved)
        {
            SourceInstanceId = sourceInstanceId;
            OwnerPlayerId = ownerPlayerId;
            CommandName = commandName ?? string.Empty;
            RequestedTargetInstanceId = requestedTargetInstanceId;
            ResolvedTargetInstanceId = resolvedTargetInstanceId;
            UsedFallbackTarget = usedFallbackTarget;
            GatePassed = gatePassed;
            SpendSoulOutcome = spendSoulOutcome;
            SoulCost = soulCost;
        }

        /// <inheritdoc />
        public override string ToString()
        {
            if (SpendSoulOutcome != SpendSoulOutcome.NotApplicable)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} (Src={1}, SoulCost={2}, Outcome={3}, GatePassed={4})",
                    CommandName,
                    SourceInstanceId,
                    SoulCost,
                    SpendSoulOutcome,
                    GatePassed);
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} (Src={1}, ReqTarget={2}, ResolvedTarget={3}, Fallback={4}, GatePassed={5})",
                CommandName,
                SourceInstanceId,
                RequestedTargetInstanceId,
                ResolvedTargetInstanceId,
                UsedFallbackTarget,
                GatePassed);
        }
    }

    /// <summary>Emitted if EffectTriggerStack hits the 64-wave recursion cap.</summary>
    public sealed class TriggerDepthCapReachedEvent : GameEvent
    {
        public int MaxDepth { get; }

        public TriggerDepthCapReachedEvent(int maxDepth)
            : base(GameEventType.TriggerDepthCapReached)
        {
            MaxDepth = maxDepth;
        }
    }

    /// <summary>Emitted when a player must draw from an empty deck (Reaper Rule, GDD Section 2.2).</summary>
    public sealed class EmptyDeckLossEvent : GameEvent
    {
        public int LosingPlayerId { get; }

        public EmptyDeckLossEvent(int losingPlayerId)
            : base(GameEventType.EmptyDeckLoss)
        {
            LosingPlayerId = losingPlayerId;
        }
    }

    /// <summary>Emitted once when MatchResult transitions from Ongoing to a terminal outcome.</summary>
    public sealed class MatchEndedEvent : GameEvent
    {
        public MatchResult Result { get; }
        public string Reason { get; }

        public MatchEndedEvent(MatchResult result, string reason)
            : base(GameEventType.MatchEnded)
        {
            Result = result;
            Reason = reason ?? string.Empty;
        }
    }
}
