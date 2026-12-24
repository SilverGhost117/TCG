using System;
using System.Collections.Generic;
using System.Globalization;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Deck;
using Aethercrown.Core.Random;

namespace Aethercrown.Unity.Economy
{
    /// <summary>
    /// Deterministic, platform-agnostic pack opening, pity timer, auto-disenchant, crafting, and
    /// owned-deck validation service built strictly on Docs/PACK_ECONOMY.md and Aethercrown.Core.
    /// Contains zero platform SDK references (no Steamworks, no Google Play Billing).
    /// </summary>
    public sealed class PackOpeningService
    {
        private readonly CardDatabase _database;
        private readonly PackEconomyConfig _config;
        private readonly List<CardData>[] _collectiblePoolByRarity;
        private readonly IRandomProvider _defaultRng;

        /// <summary>Gets the economy configuration driving drop weights, pity thresholds, and Dust tables.</summary>
        public PackEconomyConfig Config => _config;

        /// <summary>Gets the card database backing pack pools and crafting lookups.</summary>
        public CardDatabase Database => _database;

        /// <summary>
        /// Initializes a new <see cref="PackOpeningService"/> using deterministic <see cref="Xoshiro256StarStarRandom"/>.
        /// </summary>
        public PackOpeningService(
            CardDatabase database,
            PackEconomyConfig config = null,
            IRandomProvider randomProvider = null,
            ulong defaultSeed = 20261224UL)
        {
            _database = database ?? throw new ArgumentNullException(nameof(database));
            _config = config ?? PackEconomyConfig.Baseline;
            _defaultRng = randomProvider ?? new Xoshiro256StarStarRandom(defaultSeed);

            _collectiblePoolByRarity = new List<CardData>[4];
            for (int i = 0; i < 4; i++)
            {
                _collectiblePoolByRarity[i] = new List<CardData>();
            }

            IReadOnlyList<CardData> collectible = _database.GetCollectibleCards();
            for (int i = 0; i < collectible.Count; i++)
            {
                CardData card = collectible[i];
                if (!card.IsToken)
                {
                    _collectiblePoolByRarity[PackEconomyConfig.RarityToIndex(card.Rarity)].Add(card);
                }
            }
        }

        /// <summary>
        /// Purchases <paramref name="packCount"/> packs with earned Gold (100 Gold/pack).
        /// </summary>
        public bool TryPurchasePacksWithGold(PlayerCollectionState account, int packCount, out string errorReason)
        {
            if (account == null)
            {
                throw new ArgumentNullException(nameof(account));
            }

            if (packCount <= 0)
            {
                errorReason = "Pack count must be >= 1.";
                return false;
            }

            int totalCost = _config.PackGoldCost * packCount;
            if (account.GoldBalance < totalCost)
            {
                errorReason = string.Format(
                    CultureInfo.InvariantCulture,
                    "Insufficient Gold: need {0}, have {1}.",
                    totalCost,
                    account.GoldBalance);
                return false;
            }

            account.GoldBalance -= totalCost;
            account.UnopenedPackCount += packCount;
            errorReason = string.Empty;
            return true;
        }

        /// <summary>
        /// Opens 1 unopened pack from <paramref name="account"/> using either an explicit authoritative
        /// <paramref name="authoritativePackSeed"/> or the service's deterministic <see cref="IRandomProvider"/>.
        /// Applies Slots 1–4 weights, Slot 5 Rare+ guarantee, 10-pack Epic &amp; 30-pack Legendary pity timers,
        /// optional duplicate protection, and automatic disenchanting of 4th+ copies into Dust.
        /// </summary>
        public PackOpeningResult OpenPack(PlayerCollectionState account, ulong? authoritativePackSeed = null)
        {
            if (account == null)
            {
                throw new ArgumentNullException(nameof(account));
            }

            if (account.UnopenedPackCount < 1)
            {
                return PackOpeningResult.Failed("Account has no unopened packs remaining.");
            }

            for (int r = 0; r < 4; r++)
            {
                if (_collectiblePoolByRarity[r].Count == 0)
                {
                    return PackOpeningResult.Failed("Collectible pool is missing cards for rarity index " + r + ".");
                }
            }

            ulong usedSeed;
            IRandomProvider rng;
            if (authoritativePackSeed.HasValue)
            {
                usedSeed = authoritativePackSeed.Value;
                rng = new Xoshiro256StarStarRandom(usedSeed);
            }
            else
            {
                usedSeed = _defaultRng.NextUInt64();
                rng = new Xoshiro256StarStarRandom(usedSeed);
            }

            int cardCount = _config.CardsPerPack;
            var rolledRarities = new Rarity[cardCount];

            // Roll Slots 1..4 (standard weights) and Slot 5 (guaranteed Rare+).
            for (int slot = 0; slot < cardCount - 1; slot++)
            {
                rolledRarities[slot] = RollRarity(rng, useSlot5RarePlus: false);
            }

            rolledRarities[cardCount - 1] = RollRarity(rng, useSlot5RarePlus: true);

            bool naturalHasEpic = false;
            bool naturalHasLegendary = false;
            for (int slot = 0; slot < cardCount; slot++)
            {
                if (rolledRarities[slot] == Rarity.Epic)
                {
                    naturalHasEpic = true;
                }
                else if (rolledRarities[slot] == Rarity.Legendary)
                {
                    naturalHasLegendary = true;
                }
            }

            // Pity rules strictly matching Docs/PACK_ECONOMY.md §1:
            // - Epic pity at 10th pack (9 prior misses) -> Slot 5 upgraded to Epic.
            // - Legendary pity at 30th pack (29 prior misses) -> Slot 5 upgraded to Legendary.
            // - If both would trigger on the same pack, Legendary takes precedence and the Epic counter keeps its value.
            // - A natural Epic or Legendary resets Epic counter; a natural Legendary resets Legendary counter.
            bool wouldTriggerLegendaryPity = !naturalHasLegendary
                && (account.PacksSinceLastLegendary + 1 >= _config.LegendaryPityThreshold);
            bool wouldTriggerEpicPity = !naturalHasLegendary && !naturalHasEpic
                && (account.PacksSinceLastEpic + 1 >= _config.EpicPityThreshold);

            bool legendaryPityTriggered = false;
            bool epicPityTriggered = false;

            if (wouldTriggerLegendaryPity)
            {
                rolledRarities[cardCount - 1] = Rarity.Legendary;
                legendaryPityTriggered = true;
                account.PacksSinceLastLegendary = 0;

                if (wouldTriggerEpicPity)
                {
                    // Both triggered on the same pack: Legendary takes precedence; Epic counter keeps its exact value.
                }
                else if (naturalHasEpic)
                {
                    account.PacksSinceLastEpic = 0;
                }
                else
                {
                    account.PacksSinceLastEpic++;
                }
            }
            else if (wouldTriggerEpicPity)
            {
                rolledRarities[cardCount - 1] = Rarity.Epic;
                epicPityTriggered = true;
                account.PacksSinceLastEpic = 0;
                account.PacksSinceLastLegendary++;
            }
            else
            {
                account.PacksSinceLastLegendary = naturalHasLegendary ? 0 : account.PacksSinceLastLegendary + 1;
                account.PacksSinceLastEpic = (naturalHasEpic || naturalHasLegendary) ? 0 : account.PacksSinceLastEpic + 1;
            }

            // Consume 1 pack and roll concrete collectible CardData per slot.
            account.UnopenedPackCount--;
            account.TotalPacksOpened++;

            var pulls = new PackCardPull[cardCount];
            int totalDustGranted = 0;

            for (int slot = 0; slot < cardCount; slot++)
            {
                Rarity slotRarity = rolledRarities[slot];
                CardData card = PickCardForRarity(rng, slotRarity, account);

                int ownedBefore = account.GetOwnedCount(card.CardId);
                bool autoDisenchanted = false;
                int dustGranted = 0;
                int newOwnedCount = ownedBefore;
                bool isNewCard = false;

                if (ownedBefore >= _config.MaxPlaysetCopies)
                {
                    autoDisenchanted = true;
                    dustGranted = _config.GetDisenchantDust(card.Rarity);
                    account.DustBalance += dustGranted;
                    totalDustGranted += dustGranted;
                }
                else
                {
                    isNewCard = ownedBefore == 0;
                    newOwnedCount = ownedBefore + 1;
                    account.SetOwnedCount(card.CardId, newOwnedCount);
                }

                bool slotUpgradedByEpic = slot == cardCount - 1 && epicPityTriggered;
                bool slotUpgradedByLegendary = slot == cardCount - 1 && legendaryPityTriggered;

                pulls[slot] = new PackCardPull(
                    slot,
                    card,
                    isNewCard,
                    newOwnedCount,
                    autoDisenchanted,
                    dustGranted,
                    slotUpgradedByEpic,
                    slotUpgradedByLegendary);
            }

            return PackOpeningResult.Succeeded(
                usedSeed,
                pulls,
                totalDustGranted,
                epicPityTriggered,
                legendaryPityTriggered,
                account.PacksSinceLastEpic,
                account.PacksSinceLastLegendary);
        }

        /// <summary>
        /// Crafts 1 copy of <paramref name="cardId"/> using account Dust (Docs/PACK_ECONOMY.md §3).
        /// Rejects tokens, unknown IDs, copies beyond the 3-copy playset, and insufficient Dust.
        /// </summary>
        public CraftCardResult CraftCardById(PlayerCollectionState account, string cardId)
        {
            if (account == null)
            {
                throw new ArgumentNullException(nameof(account));
            }

            if (string.IsNullOrWhiteSpace(cardId) || !_database.TryGetCard(cardId.Trim(), out CardData card))
            {
                return new CraftCardResult(false, "Unknown CardId '" + (cardId ?? string.Empty) + "'.", cardId, 0, 0, account.DustBalance);
            }

            if (card.IsToken)
            {
                return new CraftCardResult(false, "Token card '" + card.CardId + "' cannot be crafted.", card.CardId, 0, 0, account.DustBalance);
            }

            int owned = account.GetOwnedCount(card.CardId);
            if (owned >= _config.MaxPlaysetCopies)
            {
                return new CraftCardResult(
                    false,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Already own maximum playset ({0}) of '{1}'.",
                        _config.MaxPlaysetCopies,
                        card.CardId),
                    card.CardId,
                    0,
                    owned,
                    account.DustBalance);
            }

            int craftCost = _config.GetCraftCost(card.Rarity);
            if (account.DustBalance < craftCost)
            {
                return new CraftCardResult(
                    false,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Insufficient Dust to craft '{0}' ({1}): need {2}, have {3}.",
                        card.CardId,
                        card.Rarity,
                        craftCost,
                        account.DustBalance),
                    card.CardId,
                    0,
                    owned,
                    account.DustBalance);
            }

            account.DustBalance -= craftCost;
            int newOwned = owned + 1;
            account.SetOwnedCount(card.CardId, newOwned);

            return new CraftCardResult(true, string.Empty, card.CardId, craftCost, newOwned, account.DustBalance);
        }

        /// <summary>
        /// Manually disenchants <paramref name="count"/> owned copies of <paramref name="cardId"/> into Dust.
        /// Per Docs/PACK_ECONOMY.md §3, disenchanting copies when owning &lt;= 3 requires <paramref name="confirmBelowPlayset"/> = true.
        /// </summary>
        public DisenchantCardResult DisenchantCard(
            PlayerCollectionState account,
            string cardId,
            int count = 1,
            bool confirmBelowPlayset = false)
        {
            if (account == null)
            {
                throw new ArgumentNullException(nameof(account));
            }

            if (count <= 0)
            {
                return new DisenchantCardResult(false, "Disenchant count must be >= 1.", cardId, 0, 0, 0, account.DustBalance);
            }

            if (string.IsNullOrWhiteSpace(cardId) || !_database.TryGetCard(cardId.Trim(), out CardData card))
            {
                return new DisenchantCardResult(false, "Unknown CardId '" + (cardId ?? string.Empty) + "'.", cardId, 0, 0, 0, account.DustBalance);
            }

            if (card.IsToken)
            {
                return new DisenchantCardResult(false, "Token cards cannot be disenchanted.", card.CardId, 0, 0, 0, account.DustBalance);
            }

            int owned = account.GetOwnedCount(card.CardId);
            if (owned < count)
            {
                return new DisenchantCardResult(false, "Cannot disenchant more copies than owned.", card.CardId, 0, 0, owned, account.DustBalance);
            }

            int remaining = owned - count;
            if (remaining < _config.MaxPlaysetCopies && !confirmBelowPlayset)
            {
                return new DisenchantCardResult(
                    false,
                    "Disenchanting copies within the 3-copy playset requires explicit confirmation.",
                    card.CardId,
                    0,
                    0,
                    owned,
                    account.DustBalance);
            }

            int dustGained = _config.GetDisenchantDust(card.Rarity) * count;
            account.SetOwnedCount(card.CardId, remaining);
            account.DustBalance += dustGained;

            return new DisenchantCardResult(true, string.Empty, card.CardId, count, dustGained, remaining, account.DustBalance);
        }

        /// <summary>
        /// Enforces <see cref="DeckValidator"/> legality (40 cards, 1 Main Faction + Neutral, max 3 copies,
        /// zero tokens, optional seasonal set-rotation allowlist) AND verifies the player owns all copies in the deck.
        /// </summary>
        public OwnedDeckValidationResult ValidateOwnedDeck(
            PlayerCollectionState account,
            Faction mainFaction,
            IReadOnlyList<string> deckCardIds,
            CardSetAllowlist setAllowlist = null)
        {
            if (account == null)
            {
                throw new ArgumentNullException(nameof(account));
            }

            DeckValidationResult rulesResult = DeckValidator.Validate(mainFaction, deckCardIds, _database, setAllowlist);
            var requiredCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            var orderedIds = new List<string>();

            if (deckCardIds != null)
            {
                for (int i = 0; i < deckCardIds.Count; i++)
                {
                    string id = deckCardIds[i];
                    if (string.IsNullOrWhiteSpace(id))
                    {
                        continue;
                    }

                    if (requiredCounts.TryGetValue(id, out int existing))
                    {
                        requiredCounts[id] = existing + 1;
                    }
                    else
                    {
                        requiredCounts[id] = 1;
                        orderedIds.Add(id);
                    }
                }
            }

            var missing = new List<string>();
            for (int i = 0; i < orderedIds.Count; i++)
            {
                string id = orderedIds[i];
                if (account.GetOwnedCount(id) < requiredCounts[id])
                {
                    missing.Add(id);
                }
            }

            return new OwnedDeckValidationResult(rulesResult, missing);
        }

        private Rarity RollRarity(IRandomProvider rng, bool useSlot5RarePlus)
        {
            int roll = rng.NextInt(0, 1000);
            int acc = 0;
            Rarity[] order = { Rarity.Common, Rarity.Rare, Rarity.Epic, Rarity.Legendary };

            for (int i = 0; i < 4; i++)
            {
                Rarity r = order[i];
                int weight = useSlot5RarePlus
                    ? _config.GetSlot5WeightPerMille(r)
                    : _config.GetSlot1To4WeightPerMille(r);
                acc += weight;
                if (roll < acc)
                {
                    return r;
                }
            }

            return Rarity.Legendary;
        }

        private CardData PickCardForRarity(IRandomProvider rng, Rarity rarity, PlayerCollectionState account)
        {
            List<CardData> candidates = _collectiblePoolByRarity[PackEconomyConfig.RarityToIndex(rarity)];

            if (_config.DuplicateProtection)
            {
                var incomplete = new List<CardData>(candidates.Count);
                for (int i = 0; i < candidates.Count; i++)
                {
                    CardData candidate = candidates[i];
                    if (account.GetOwnedCount(candidate.CardId) < _config.MaxPlaysetCopies)
                    {
                        incomplete.Add(candidate);
                    }
                }

                if (incomplete.Count > 0)
                {
                    return incomplete[rng.NextInt(0, incomplete.Count)];
                }
            }

            return candidates[rng.NextInt(0, candidates.Count)];
        }
    }
}
