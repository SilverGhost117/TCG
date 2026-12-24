using System;
using System.Collections.Generic;
using Aethercrown.Core.Cards;

namespace Aethercrown.Core.Simulation
{
    /// <summary>
    /// Live runtime card entity in a match (GDD Section 7.2).
    /// Supports deterministic DeepClone() and strict Evolution state isolation via CardData.GetState(IsEvolved).
    /// </summary>
    public sealed class CardInstance
    {
        private readonly List<StatModifier> _modifiers;

        /// <summary>Gets the unique monotonic runtime ID assigned deterministically during the match.</summary>
        public int InstanceId { get; }

        /// <summary>Gets the owning player index (0 or 1).</summary>
        public int OwnerPlayerId { get; }

        /// <summary>Gets the immutable static blueprint for this card.</summary>
        public CardData Definition { get; }

        /// <summary>Gets the zone this card currently occupies.</summary>
        public CardZone CurrentZone { get; internal set; }

        /// <summary>Gets the 0..4 battlefield slot index, or -1 when not on the Board.</summary>
        public int BoardSlotIndex { get; internal set; }

        /// <summary>Gets whether this Unit has Evolved.</summary>
        public bool IsEvolved { get; internal set; }

        /// <summary>Gets the current playable Mana cost (floor 0, reduced by AttuneCharges).</summary>
        public int CurrentManaCost { get; internal set; }

        /// <summary>Gets the current Attack stat.</summary>
        public int CurrentAttack { get; internal set; }

        /// <summary>Gets the current Health stat (or remaining Countdown ticks for a Relic).</summary>
        public int CurrentHealth { get; internal set; }

        /// <summary>Gets the maximum Health stat.</summary>
        public int MaxHealth { get; internal set; }

        /// <summary>Gets the bitmask of active keywords on this instance.</summary>
        public KeywordMask ActiveKeywords { get; internal set; }

        /// <summary>Gets the accumulated Attune charge count while in hand.</summary>
        public int AttuneCharges { get; internal set; }

        /// <summary>Gets the number of attacks declared by this unit during the current turn.</summary>
        public int AttacksUsedThisTurn { get; internal set; }

        /// <summary>Gets the maximum number of attacks allowed per turn (default 1).</summary>
        public int MaxAttacksPerTurn { get; internal set; }

        /// <summary>Gets the owner's TurnNumber on which this card entered the Board (-1 if never summoned).</summary>
        public int SummonedOnTurn { get; internal set; }

        /// <summary>Gets whether this card is marked for immediate destruction on the next state-based check (e.g., Bane).</summary>
        public bool MarkedForDestruction { get; internal set; }

        /// <summary>Gets the active stat modifiers on this instance.</summary>
        public IReadOnlyList<StatModifier> Modifiers => _modifiers;

        /// <summary>
        /// Initializes a new runtime <see cref="CardInstance"/> in its Base state.
        /// </summary>
        public CardInstance(int instanceId, int ownerPlayerId, CardData definition, CardZone initialZone)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            if (ownerPlayerId != 0 && ownerPlayerId != 1)
            {
                throw new ArgumentOutOfRangeException(nameof(ownerPlayerId), ownerPlayerId, "OwnerPlayerId must be 0 or 1.");
            }

            InstanceId = instanceId;
            OwnerPlayerId = ownerPlayerId;
            Definition = definition;
            CurrentZone = initialZone;
            BoardSlotIndex = -1;
            IsEvolved = false;

            CardStateData baseState = definition.GetState(false);
            CurrentManaCost = definition.ManaCost;
            CurrentAttack = baseState.Attack;
            CurrentHealth = baseState.Health;
            MaxHealth = baseState.Health;
            ActiveKeywords = KeywordMaskHelper.FromKeywordList(baseState.Keywords);
            AttuneCharges = 0;
            AttacksUsedThisTurn = 0;
            MaxAttacksPerTurn = 1;
            SummonedOnTurn = -1;
            MarkedForDestruction = false;
            _modifiers = new List<StatModifier>(2);
        }

        private CardInstance(CardInstance source)
        {
            InstanceId = source.InstanceId;
            OwnerPlayerId = source.OwnerPlayerId;
            Definition = source.Definition;
            CurrentZone = source.CurrentZone;
            BoardSlotIndex = source.BoardSlotIndex;
            IsEvolved = source.IsEvolved;
            CurrentManaCost = source.CurrentManaCost;
            CurrentAttack = source.CurrentAttack;
            CurrentHealth = source.CurrentHealth;
            MaxHealth = source.MaxHealth;
            ActiveKeywords = source.ActiveKeywords;
            AttuneCharges = source.AttuneCharges;
            AttacksUsedThisTurn = source.AttacksUsedThisTurn;
            MaxAttacksPerTurn = source.MaxAttacksPerTurn;
            SummonedOnTurn = source.SummonedOnTurn;
            MarkedForDestruction = source.MarkedForDestruction;
            _modifiers = new List<StatModifier>(source._modifiers.Count);
            for (int i = 0; i < source._modifiers.Count; i++)
            {
                _modifiers.Add(source._modifiers[i]);
            }
        }

        /// <summary>
        /// Returns true if the specified <see cref="CardKeyword"/> is currently active on this instance.
        /// </summary>
        public bool HasKeyword(CardKeyword keyword)
        {
            return KeywordMaskHelper.Has(ActiveKeywords, keyword);
        }

        /// <summary>
        /// Returns true if all bits of <paramref name="mask"/> are currently active on this instance.
        /// </summary>
        public bool HasKeyword(KeywordMask mask)
        {
            return KeywordMaskHelper.Has(ActiveKeywords, mask);
        }

        /// <summary>
        /// Returns the active <see cref="CardStateData"/> strictly matching <see cref="IsEvolved"/> (Spec Fix 3).
        /// </summary>
        public CardStateData GetActiveStateData()
        {
            return Definition.GetState(IsEvolved);
        }

        internal void AddKeyword(CardKeyword keyword)
        {
            ActiveKeywords |= KeywordMaskHelper.FromKeyword(keyword);
        }

        internal void RemoveKeyword(CardKeyword keyword)
        {
            ActiveKeywords &= ~KeywordMaskHelper.FromKeyword(keyword);
        }

        internal void ApplyStatBuff(int attackDelta, int healthDelta, bool expiresAtTurnEnd, string sourceTag)
        {
            _modifiers.Add(new StatModifier(attackDelta, healthDelta, expiresAtTurnEnd, sourceTag));
            CurrentAttack = Math.Max(0, CurrentAttack + attackDelta);
            if (healthDelta > 0)
            {
                MaxHealth += healthDelta;
                CurrentHealth += healthDelta;
            }
            else if (healthDelta < 0)
            {
                MaxHealth = Math.Max(0, MaxHealth + healthDelta);
                if (CurrentHealth > MaxHealth)
                {
                    CurrentHealth = MaxHealth;
                }
            }
        }

        internal void ExpireEndOfTurnModifiers()
        {
            if (_modifiers.Count == 0)
            {
                return;
            }

            int attackToRemove = 0;
            int healthToRemove = 0;
            bool removedAny = false;

            for (int i = _modifiers.Count - 1; i >= 0; i--)
            {
                if (_modifiers[i].ExpiresAtTurnEnd)
                {
                    attackToRemove += _modifiers[i].AttackDelta;
                    healthToRemove += _modifiers[i].HealthDelta;
                    _modifiers.RemoveAt(i);
                    removedAny = true;
                }
            }

            if (!removedAny)
            {
                return;
            }

            CurrentAttack = Math.Max(0, CurrentAttack - attackToRemove);
            if (healthToRemove > 0)
            {
                MaxHealth = Math.Max(1, MaxHealth - healthToRemove);
                if (CurrentHealth > MaxHealth)
                {
                    CurrentHealth = MaxHealth;
                }
            }
        }

        /// <summary>
        /// Transitions this Unit into its Evolved state with damage preservation and strict
        /// Evolved keyword isolation + engine-granted Rush (GDD Section 4.2, 4.3 &amp; Spec Fix 3).
        /// </summary>
        internal void ApplyEvolution()
        {
            if (Definition.CardType != CardType.Unit || IsEvolved)
            {
                return;
            }

            IsEvolved = true;

            int attackDelta = Definition.EvoAttackDelta;
            int healthDelta = Definition.EvoHealthDelta;

            CurrentAttack = Math.Max(0, CurrentAttack + attackDelta);
            MaxHealth = Math.Max(1, MaxHealth + healthDelta);
            CurrentHealth = Math.Max(1, CurrentHealth + healthDelta);

            // Spec Fix 3: Read Evolved keywords strictly from CardData.GetState(true), plus engine-granted Rush.
            CardStateData evoState = Definition.GetState(true);
            ActiveKeywords = KeywordMaskHelper.FromKeywordList(evoState.Keywords) | KeywordMask.Rush;
        }

        /// <summary>
        /// Resets this card to its pristine Base state when returned to Hand via Bounce.
        /// </summary>
        internal void ResetToBaseForHand()
        {
            CardStateData baseState = Definition.GetState(false);
            IsEvolved = false;
            BoardSlotIndex = -1;
            CurrentManaCost = Definition.ManaCost;
            CurrentAttack = baseState.Attack;
            CurrentHealth = baseState.Health;
            MaxHealth = baseState.Health;
            ActiveKeywords = KeywordMaskHelper.FromKeywordList(baseState.Keywords);
            AttuneCharges = 0;
            AttacksUsedThisTurn = 0;
            MaxAttacksPerTurn = 1;
            SummonedOnTurn = -1;
            MarkedForDestruction = false;
            _modifiers.Clear();
        }

        /// <summary>
        /// Adds Attune charges and reduces <see cref="CurrentManaCost"/> down to a floor of 0.
        /// </summary>
        internal void ApplyAttuneCharges(int charges)
        {
            if (charges <= 0)
            {
                return;
            }

            AttuneCharges += charges;
            int reduced = Definition.ManaCost - AttuneCharges;
            CurrentManaCost = reduced < 0 ? 0 : reduced;
        }

        /// <summary>
        /// Creates an independent deep clone of this <see cref="CardInstance"/>.
        /// </summary>
        public CardInstance DeepClone()
        {
            return new CardInstance(this);
        }
    }
}
