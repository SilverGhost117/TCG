using System;
using System.Collections.Generic;
using Aethercrown.Core.Cards;
using UnityEngine;

namespace Aethercrown.Unity.Cards
{
    /// <summary>
    /// Unity-serializable mirror of <see cref="CardStateData"/> for Base or Evolved state Inspector preview.
    /// </summary>
    [Serializable]
    public sealed class SerializableCardState
    {
        [SerializeField] private int _attack;
        [SerializeField] private int _health;
        [SerializeField] private List<SerializableKeywordEntry> _keywords = new List<SerializableKeywordEntry>();
        [SerializeField] private List<string> _effectScripts = new List<string>();
        [TextArea(2, 5)]
        [SerializeField] private string _cardText = string.Empty;

        /// <summary>Gets the printed Attack value.</summary>
        public int Attack => _attack;

        /// <summary>Gets the printed Health or Relic Countdown value.</summary>
        public int Health => _health;

        /// <summary>Gets the serialized keywords list.</summary>
        public IReadOnlyList<SerializableKeywordEntry> Keywords => _keywords;

        /// <summary>Gets the serialized DSL effect scripts.</summary>
        public IReadOnlyList<string> EffectScripts => _effectScripts;

        /// <summary>Gets the player-facing rules text.</summary>
        public string CardText => _cardText;

        /// <summary>
        /// Populates all serialized fields from an immutable Core <see cref="CardStateData"/>.
        /// </summary>
        public void PopulateFrom(CardStateData state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            _attack = state.Attack;
            _health = state.Health;
            _keywords = new List<SerializableKeywordEntry>(state.Keywords.Count);
            for (int i = 0; i < state.Keywords.Count; i++)
            {
                _keywords.Add(SerializableKeywordEntry.FromCore(state.Keywords[i]));
            }

            _effectScripts = new List<string>(state.EffectScripts.Count);
            for (int i = 0; i < state.EffectScripts.Count; i++)
            {
                _effectScripts.Add(state.EffectScripts[i]);
            }

            _cardText = state.CardText;
        }

        /// <summary>
        /// Reconstructs an immutable Core <see cref="CardStateData"/> from this serialized mirror.
        /// </summary>
        public CardStateData ToCore()
        {
            var keywords = new List<KeywordEntry>(_keywords != null ? _keywords.Count : 0);
            if (_keywords != null)
            {
                for (int i = 0; i < _keywords.Count; i++)
                {
                    keywords.Add(_keywords[i].ToCore());
                }
            }

            return new CardStateData(
                _attack,
                _health,
                keywords,
                _effectScripts,
                _cardText);
        }
    }
}
