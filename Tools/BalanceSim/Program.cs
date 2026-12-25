using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Deck;
using Aethercrown.Core.Import;
using Aethercrown.Core.Rules;
using Aethercrown.Core.Simulation;

namespace Aethercrown.BalanceSim
{
    /// <summary>
    /// Headless AI-vs-AI balance simulator for Aethercrown: Ascension.
    /// Rules come exclusively from Aethercrown.Core (TurnPhaseMachine); this tool
    /// only supplies decklists, a deterministic greedy 1-ply bot, and statistics.
    /// The bot scores every legal action by executing it on a GameState.DeepClone()
    /// and evaluating the resulting position, so bot decisions can never diverge
    /// from engine rules.
    /// </summary>
    internal static class Program
    {
        private static readonly Faction[] Factions =
        {
            Faction.Solara, Faction.Umbral, Faction.Sylvan, Faction.Pyroclast, Faction.Astral
        };

        private static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0] : "balance";
            if (mode == "pack-montecarlo")
            {
                return PackMonteCarlo.Run(args);
            }
            if (mode == "archetypes")
            {
                return ArchetypeSim.Run(args);
            }
            if (mode != "balance")
            {
                Console.Error.WriteLine("Usage: BalanceSim [balance|archetypes|pack-montecarlo] [options]");
                return 2;
            }
            return RunBalance(args);
        }

        internal static string GetArg(string[] args, string name, string fallback)
        {
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == name) return args[i + 1];
            }
            return fallback;
        }

        private static int RunBalance(string[] args)
        {
            int matchesPerCell = int.Parse(GetArg(args, "--matches-per-cell", "100"), CultureInfo.InvariantCulture);
            ulong baseSeed = ulong.Parse(GetArg(args, "--seed", "20261224"), CultureInfo.InvariantCulture);
            string csvPath = GetArg(args, "--csv", FindRepoFile("Docs/CARD_DATABASE.csv"));
            string outPath = GetArg(args, "--out", "");

            var importer = new CardCsvImporter();
            CardCsvImportResult import = importer.ImportFromFile(csvPath);
            if (!import.IsSuccess)
            {
                Console.Error.WriteLine("CSV import failed:");
                foreach (CardCsvValidationError e in import.Errors) Console.Error.WriteLine("  " + e);
                return 1;
            }
            CardDatabase db = import.BuildDatabase();
            Console.WriteLine("Imported " + db.Count + " cards from " + csvPath);

            // Identical deck recipe shape for every faction, to isolate faction effects:
            // 2x each faction collectible card + a fixed Neutral package filling to 40.
            var decks = new Dictionary<Faction, List<string>>();
            foreach (Faction f in Factions)
            {
                List<string> deck = BuildStarterDeck(db, f);
                DeckValidationResult v = DeckValidator.Validate(f, deck, db);
                if (!v.IsValid)
                {
                    Console.Error.WriteLine("Deck for " + f + " is illegal:");
                    foreach (DeckValidationError e in v.Errors) Console.Error.WriteLine("  " + e);
                    return 1;
                }
                decks[f] = deck;
                Console.WriteLine(f + " deck: 40 cards, DeckValidator OK");
            }

            var stats = new SimStats();
            var machine = new TurnPhaseMachine();
            int totalMatches = 0;
            for (int i = 0; i < Factions.Length; i++)
            {
                for (int j = 0; j < Factions.Length; j++)
                {
                    // Each cell: half the matches row-faction goes first, half column-faction.
                    for (int m = 0; m < matchesPerCell; m++)
                    {
                        bool rowFirst = (m % 2 == 0);
                        ulong seed = baseSeed + (ulong)(totalMatches * 7919 + 17);
                        MatchOutcome o = PlayMatch(machine, db, Factions[i], decks[Factions[i]],
                                                   Factions[j], decks[Factions[j]], rowFirst, seed);
                        stats.Record(Factions[i], Factions[j], rowFirst, o);
                        totalMatches++;
                    }
                    Console.WriteLine("cell " + Factions[i] + " vs " + Factions[j] + " done (" + totalMatches + " matches)");
                }
            }

            string json = stats.ToJson(matchesPerCell, baseSeed);
            Console.WriteLine(json);
            if (outPath.Length > 0)
            {
                File.WriteAllText(outPath, json);
                Console.WriteLine("Wrote " + outPath);
            }
            return 0;
        }

        internal static string FindRepoFile(string relative)
        {
            // Walk up from the working directory and from the binary location.
            string[] starts = { Directory.GetCurrentDirectory(), AppContext.BaseDirectory };
            foreach (string start in starts)
            {
                string dir = start;
                for (int depth = 0; depth < 8 && dir != null; depth++)
                {
                    string candidate = Path.Combine(dir, relative);
                    if (File.Exists(candidate)) return candidate;
                    dir = Directory.GetParent(dir)?.FullName;
                }
            }
            return relative;
        }

        internal static List<string> BuildStarterDeck(CardDatabase db, Faction faction)
        {
            var deck = new List<string>(40);
            foreach (CardData card in db.GetByFaction(faction, includeTokens: false))
            {
                for (int copy = 0; copy < 2; copy++) deck.Add(card.CardId);
            }
            // Fixed Neutral package filling to 40: early curve, Ward, Relic
            // removal, free-evolve payoff. (12-card factions: 24 + 16.)
            string[] neutral = { "NEU_001", "NEU_001", "NEU_001", "NEU_002", "NEU_002",
                                 "NEU_002", "NEU_003", "NEU_003", "NEU_003", "NEU_004",
                                 "NEU_004", "NEU_005", "NEU_005", "NEU_006", "NEU_007",
                                 "NEU_009" };
            for (int i = 0; deck.Count < 40 && i < neutral.Length; i++) deck.Add(neutral[i]);
            return deck;
        }

        internal sealed class MatchOutcome
        {
            public int WinnerSeat;          // 0, 1, or -1 for draw
            public int PlayerTurns;         // total player-turns taken
            public int WinnerTurnNumber;    // TurnNumber of the player who took the last turn
            public int WinnerLeaderHealth;
            public HashSet<string>[] PlayedBySeat = { new HashSet<string>(), new HashSet<string>() };
            public Dictionary<string, int>[] PlayCountBySeat =
                { new Dictionary<string, int>(), new Dictionary<string, int>() };
            public Dictionary<string, int>[] EvolveCountBySeat =
                { new Dictionary<string, int>(), new Dictionary<string, int>() };
            public int[] FreeEvolves = new int[2];
            public int[] ManualEvolves = new int[2];
            public int[] FirstEvolveTurn = { -1, -1 }; // own TurnNumber of first manual evolve
            public int ActionCapHits;
        }

        internal static MatchOutcome PlayMatch(TurnPhaseMachine machine, CardDatabase db,
            Faction factionA, List<string> deckA, Faction factionB, List<string> deckB,
            bool aGoesFirst, ulong seed)
        {
            GameState state = machine.CreateMatch(db, factionA, deckA, factionB, deckB, seed,
                out _, forcedFirstPlayerIndex: aGoesFirst ? 0 : 1);
            var outcome = new MatchOutcome();

            // Mulligan: replace cards costing 5+ (keep the early curve).
            for (int seat = 0; seat < 2; seat++)
            {
                var replace = new List<int>();
                foreach (CardInstance c in state.GetPlayer(seat).Hand)
                {
                    if (c.Definition.ManaCost >= 5) replace.Add(c.InstanceId);
                }
                Collect(machine.ExecuteAction(state, PlayerAction.SubmitMulligan(seat, replace)), state, outcome);
            }

            int guard = 0;
            while (state.MatchResult == MatchResult.Ongoing && guard++ < 4000)
            {
                int active = state.ActivePlayerIndex;
                PlayerAction action = Bot.ChooseAction(machine, state, active);
                List<GameEvent> events = machine.ExecuteAction(state, action);
                Collect(events, state, outcome);
                if (action.ActionType == PlayerActionType.EndTurn)
                {
                    outcome.PlayerTurns++;
                }
            }
            if (state.MatchResult == MatchResult.Ongoing)
            {
                outcome.ActionCapHits++;
                outcome.WinnerSeat = -1;
            }
            else if (state.MatchResult == MatchResult.Draw)
            {
                outcome.WinnerSeat = -1;
            }
            else
            {
                outcome.WinnerSeat = state.MatchResult == MatchResult.Player1Win ? 0 : 1;
                outcome.WinnerLeaderHealth = state.GetPlayer(outcome.WinnerSeat).LeaderHealth;
            }
            outcome.WinnerTurnNumber = Math.Max(state.Player0.TurnNumber, state.Player1.TurnNumber);
            return outcome;
        }

        private static void Collect(List<GameEvent> events, GameState state, MatchOutcome outcome)
        {
            foreach (GameEvent e in events)
            {
                if (e is CardPlayedEvent played)
                {
                    outcome.PlayedBySeat[played.PlayerId].Add(played.CardId);
                    Bump(outcome.PlayCountBySeat[played.PlayerId], played.CardId);
                }
                else if (e is UnitEvolvedEvent evolved)
                {
                    Bump(outcome.EvolveCountBySeat[evolved.PlayerId], evolved.CardId);
                    if (evolved.IsManual)
                    {
                        outcome.ManualEvolves[evolved.PlayerId]++;
                        if (outcome.FirstEvolveTurn[evolved.PlayerId] < 0)
                        {
                            outcome.FirstEvolveTurn[evolved.PlayerId] =
                                state.GetPlayer(evolved.PlayerId).TurnNumber;
                        }
                    }
                    else
                    {
                        outcome.FreeEvolves[evolved.PlayerId]++;
                    }
                }
            }
        }

        private static void Bump(Dictionary<string, int> map, string key)
        {
            map.TryGetValue(key, out int n);
            map[key] = n + 1;
        }
    }

    /// <summary>Deterministic greedy 1-ply bot. Scores positions, never touches rules.</summary>
    internal static class Bot
    {
        public static PlayerAction ChooseAction(TurnPhaseMachine machine, GameState state, int me)
        {
            double baseline = Evaluate(state, me);
            PlayerAction best = PlayerAction.EndTurn(me);
            double bestScore = EvaluateAfter(machine, state, best, me)
                               - state.GetPlayer(me).CurrentMana * 0.35; // unspent mana is wasted
            foreach (PlayerAction candidate in GenerateCandidates(machine, state, me))
            {
                double score = EvaluateAfter(machine, state, candidate, me);
                // Small deterministic preferences to break ties toward proactive lines.
                if (candidate.ActionType == PlayerActionType.PlayCard) score += 0.05;
                if (candidate.ActionType == PlayerActionType.EvolveUnit) score += 0.04;
                if (candidate.ActionType == PlayerActionType.DeclareAttack) score += 0.30;
                score -= SpendSoulPenalty(state, me, candidate);
                if (score > bestScore + 1e-9)
                {
                    bestScore = score;
                    best = candidate;
                }
            }
            // Hold clearly losing plays (e.g. healing at full HP, AoE into empty board):
            // if the best non-EndTurn action is much worse than the current position, pass.
            if (best.ActionType != PlayerActionType.EndTurn && bestScore < baseline - 2.5)
            {
                return PlayerAction.EndTurn(me);
            }
            return best;
        }

        /// <summary>
        /// Skill rule for Soulcraft: do not burn Souls on a small payoff when
        /// they are being saved for a bigger one. Penalizes paying a gate when
        /// (a) a larger SpendSoul payoff is in hand (or on a board unit's
        /// Evolution) and paying now would leave it unaffordable, or
        /// (b) the payoff is face damage only, the enemy Leader is healthy,
        /// and it is early — that damage is a finisher, not tempo.
        /// Lethal lines are never penalized (Evaluate already scores them
        /// as wins), and surplus Souls (7+) are free to spend.
        /// </summary>
        private static double SpendSoulPenalty(GameState state, int me, PlayerAction candidate)
        {
            if (!candidate.SpendSoulChoice) return 0;
            PlayerState mine = state.GetPlayer(me);
            if (mine.SoulCount >= 7) return 0;
            string script = null;
            foreach (CardInstance c in mine.Hand)
                if (c.InstanceId == candidate.SourceInstanceId)
                    script = string.Join("|", c.Definition.BaseEffectScripts);
            if (script == null)
                foreach (CardInstance c in mine.Board)
                    if (c != null && c.InstanceId == candidate.SourceInstanceId)
                        script = string.Join("|", c.Definition.EvoEffectScripts);
            if (script == null) return 0;
            int cost = SpendSoulCost(script);
            if (cost == 0 || mine.SoulCount < cost) return 0;

            double penalty = 0;
            int remaining = mine.SoulCount - cost;
            foreach (CardInstance c in mine.Hand)
            {
                if (c.InstanceId == candidate.SourceInstanceId) continue;
                int bigger = SpendSoulCost(string.Join("|", c.Definition.BaseEffectScripts));
                if (bigger > cost && remaining < bigger) penalty = Math.Max(penalty, 2.5);
            }
            foreach (CardInstance c in mine.Board)
            {
                if (c == null || c.IsEvolved || c.InstanceId == candidate.SourceInstanceId) continue;
                int bigger = SpendSoulCost(string.Join("|", c.Definition.EvoEffectScripts));
                if (bigger > cost && remaining < bigger) penalty = Math.Max(penalty, 2.5);
            }
            bool faceOnly = script.Contains("DamageLeader(")
                            && !script.Contains("DestroyUnit(")
                            && !script.Contains("Draw(");
            if (faceOnly && state.GetOpponent(me).LeaderHealth > 12 && mine.TurnNumber < 6)
                penalty = Math.Max(penalty, 3.0);
            return penalty;
        }

        private static double EvaluateAfter(TurnPhaseMachine machine, GameState state,
                                            PlayerAction action, int me)
        {
            GameState clone = state.DeepClone();
            machine.ExecuteAction(clone, action);
            return Evaluate(clone, me);
        }

        internal static double Evaluate(GameState state, int me)
        {
            if (state.MatchResult != MatchResult.Ongoing)
            {
                if (state.MatchResult == MatchResult.Draw) return 0;
                int winner = state.MatchResult == MatchResult.Player1Win ? 0 : 1;
                return winner == me ? 10000 : -10000;
            }
            PlayerState mine = state.GetPlayer(me);
            PlayerState theirs = state.GetOpponent(me);
            double score = 0;
            score += (mine.LeaderHealth - theirs.LeaderHealth) * 3.0;
            score += BoardValue(mine) - BoardValue(theirs);
            score += (mine.Hand.Count - theirs.Hand.Count) * 1.6;
            score += (mine.Deck.Count - theirs.Deck.Count) * 0.05;
            score += (mine.MaxMana - theirs.MaxMana) * 1.5;
            score += (mine.CurrentEP - theirs.CurrentEP) * 1.0;
            score += SoulValue(mine.SoulCount) - SoulValue(theirs.SoulCount);
            int enemyAttack = 0, myAttack = 0;
            foreach (CardInstance c in theirs.Board)
                if (c != null && c.Definition.CardType == CardType.Unit) enemyAttack += c.CurrentAttack;
            foreach (CardInstance c in mine.Board)
                if (c != null && c.Definition.CardType == CardType.Unit) myAttack += c.CurrentAttack;
            if (enemyAttack >= mine.LeaderHealth) score -= 15; // respect lethal on board
            if (myAttack >= theirs.LeaderHealth) score += 6;
            return score;
        }

        /// <summary>
        /// Option value of banked Souls. The first three unlock the 3-Soul
        /// payoffs (Soul Rend, Requiem of Ashes), the fourth unlocks Grim
        /// Harvester's Destroy, and value falls off once every gate is
        /// already affordable — surplus Souls should be spent, not hoarded.
        /// </summary>
        private static double SoulValue(int souls)
        {
            double[] marginal = { 1.0, 1.0, 1.0, 1.4, 0.6, 0.6 };
            double v = 0;
            for (int i = 0; i < souls; i++)
                v += i < marginal.Length ? marginal[i] : 0.2;
            return v;
        }

        private static double BoardValue(PlayerState p)
        {
            double v = 0;
            foreach (CardInstance c in p.Board)
            {
                if (c == null) continue;
                if (c.Definition.CardType == CardType.Relic)
                {
                    v += 2.0 + 0.5 * c.CurrentHealth; // CurrentHealth = Countdown remaining
                    continue;
                }
                v += c.CurrentAttack * 1.1 + c.CurrentHealth;
                if (c.HasKeyword(CardKeyword.Ward)) v += 1.5;
                if (c.HasKeyword(CardKeyword.Barrier)) v += 1.2;
                if (c.HasKeyword(CardKeyword.Bane)) v += 1.5;
                if (c.HasKeyword(CardKeyword.Drain)) v += 1.0;
                if (c.HasKeyword(CardKeyword.Haste)) v += 1.0;
                if (c.HasKeyword(CardKeyword.Rush)) v += 0.7;
                if (c.HasKeyword(CardKeyword.Stealth)) v += 1.0;
                if (c.IsEvolved) v += 1.0;
            }
            return v;
        }

        private static IEnumerable<PlayerAction> GenerateCandidates(
            TurnPhaseMachine machine, GameState state, int me)
        {
            PlayerState mine = state.GetPlayer(me);
            PlayerState theirs = state.GetOpponent(me);
            var actions = new List<PlayerAction>();

            // Play cards (with sensible target variants).
            foreach (CardInstance card in mine.Hand)
            {
                if (card.CurrentManaCost > mine.CurrentMana) continue;
                string script = string.Join("|", card.Definition.BaseEffectScripts);
                int discardId = PlayerAction.NoTarget;
                if (script.Contains("Discard("))
                {
                    discardId = BestDiscard(mine, card.InstanceId);
                    if (discardId == PlayerAction.NoTarget) continue; // cost cannot be paid
                }
                foreach (int[] targets in TargetVariants(script, state, me, card.InstanceId))
                {
                    foreach (bool spend in SoulChoices(script, mine))
                    {
                        var a = PlayerAction.PlayCard(me, card.InstanceId, targets[0], targets[1],
                            discardId, spend);
                        if (machine.ValidateAction(state, a).IsValid) actions.Add(a);
                    }
                }
            }

            // Manual evolution.
            foreach (CardInstance unit in mine.Board)
            {
                if (unit == null || unit.Definition.CardType != CardType.Unit || unit.IsEvolved) continue;
                string script = string.Join("|", unit.Definition.EvoEffectScripts);
                foreach (int[] targets in TargetVariants(script, state, me, unit.InstanceId))
                {
                    foreach (bool spend in SoulChoices(script, mine))
                    {
                        var a = PlayerAction.EvolveUnit(me, unit.InstanceId, targets[0], targets[1], spend);
                        if (machine.ValidateAction(state, a).IsValid) actions.Add(a);
                    }
                }
            }

            // Attacks: every ready unit into every enemy unit or the Leader.
            foreach (CardInstance unit in mine.Board)
            {
                if (unit == null || unit.Definition.CardType != CardType.Unit) continue;
                var face = PlayerAction.DeclareAttack(me, unit.InstanceId, PlayerAction.NoTarget);
                if (machine.ValidateAction(state, face).IsValid) actions.Add(face);
                foreach (CardInstance enemy in theirs.Board)
                {
                    if (enemy == null || enemy.Definition.CardType != CardType.Unit) continue;
                    var a = PlayerAction.DeclareAttack(me, unit.InstanceId, enemy.InstanceId);
                    if (machine.ValidateAction(state, a).IsValid) actions.Add(a);
                }
            }
            return actions;
        }

        /// <summary>
        /// Soulcraft is optional in Core (PlayerAction.SpendSoulChoice): when a
        /// script has a SpendSoul gate the bot can afford, try both paying it
        /// (tempo / finisher now) and holding the Souls (bigger payoff later).
        /// The position score plus SpendSoulPenalty decides.
        /// </summary>
        private static IEnumerable<bool> SoulChoices(string script, PlayerState mine)
        {
            int cost = SpendSoulCost(script);
            if (cost > 0 && mine.SoulCount >= cost)
            {
                yield return true;
                yield return false;
            }
            else
            {
                yield return true; // no affordable gate: choice is moot
            }
        }

        /// <summary>Largest SpendSoul(n) gate in a script, or 0 if none.</summary>
        internal static int SpendSoulCost(string script)
        {
            int best = 0, at = 0;
            while ((at = script.IndexOf("SpendSoul(", at, StringComparison.Ordinal)) >= 0)
            {
                int start = at + "SpendSoul(".Length;
                int end = script.IndexOf(')', start);
                if (end > start && int.TryParse(script.Substring(start, end - start),
                        NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                    best = Math.Max(best, n);
                at = start;
            }
            return best;
        }

        /// <summary>Returns (primary, secondary) target pairs worth trying for a script.</summary>
        private static List<int[]> TargetVariants(string script, GameState state, int me, int sourceId)
        {
            PlayerState mine = state.GetPlayer(me);
            PlayerState theirs = state.GetOpponent(me);
            var variants = new List<int[]>();
            bool wantsEnemyUnit = script.Contains("DamageUnit(") || script.Contains("DestroyUnit(")
                                  || script.Contains("BounceEnemy(");
            bool wantsAlly = script.Contains("BuffAlly(") || script.Contains("BounceAlly(")
                             || script.Contains("HealUnit(");
            bool wantsRelic = script.Contains("DestroyRelic(");
            bool wantsEvolve = script.Contains("EvolveAlly(");

            if (wantsEnemyUnit)
            {
                var enemies = SortedUnits(theirs, excludeStealth: true);
                if (enemies.Count == 0) variants.Add(new[] { PlayerAction.NoTarget, PlayerAction.NoTarget });
                for (int i = 0; i < Math.Min(3, enemies.Count); i++)
                {
                    int secondary = enemies.Count > 1
                        ? enemies[(i + 1) % enemies.Count].InstanceId
                        : enemies[i].InstanceId;
                    variants.Add(new[] { enemies[i].InstanceId, secondary });
                }
            }
            else if (wantsAlly || wantsEvolve)
            {
                var allies = SortedUnits(mine, excludeStealth: false);
                int added = 0;
                foreach (CardInstance ally in allies)
                {
                    if (ally.InstanceId == sourceId) continue;
                    if (wantsEvolve && ally.IsEvolved) continue;
                    variants.Add(new[] { ally.InstanceId, ally.InstanceId });
                    if (++added >= 2) break;
                }
                if (variants.Count == 0) variants.Add(new[] { PlayerAction.NoTarget, PlayerAction.NoTarget });
            }
            else if (wantsRelic)
            {
                int target = PlayerAction.NoTarget;
                foreach (CardInstance c in theirs.Board)
                    if (c != null && c.Definition.CardType == CardType.Relic) target = c.InstanceId;
                variants.Add(new[] { target, PlayerAction.NoTarget });
            }
            else
            {
                variants.Add(new[] { PlayerAction.NoTarget, PlayerAction.NoTarget });
            }
            return variants;
        }

        private static List<CardInstance> SortedUnits(PlayerState p, bool excludeStealth)
        {
            var units = new List<CardInstance>();
            foreach (CardInstance c in p.Board)
            {
                if (c == null || c.Definition.CardType != CardType.Unit) continue;
                if (excludeStealth && c.HasKeyword(CardKeyword.Stealth)) continue;
                units.Add(c);
            }
            units.Sort((a, b) => (b.CurrentAttack + b.CurrentHealth)
                                 .CompareTo(a.CurrentAttack + a.CurrentHealth));
            return units;
        }

        private static int BestDiscard(PlayerState mine, int playedInstanceId)
        {
            int bestId = PlayerAction.NoTarget, bestCost = -1;
            foreach (CardInstance c in mine.Hand)
            {
                if (c.InstanceId == playedInstanceId) continue;
                if (c.Definition.ManaCost > bestCost)
                {
                    bestCost = c.Definition.ManaCost;
                    bestId = c.InstanceId;
                }
            }
            return bestId;
        }
    }

    /// <summary>Aggregates match outcomes into the report statistics.</summary>
    internal sealed class SimStats
    {
        private int _matches, _firstWins, _secondWins, _draws, _capHits;
        private long _playerTurns, _winnerTurns, _winnerHp;
        private readonly int[,] _cellWins = new int[5, 5];   // row faction wins vs column
        private readonly int[,] _cellGames = new int[5, 5];
        private readonly int[,] _cellDraws = new int[5, 5];
        private readonly int[] _factionWins = new int[5];
        private readonly int[] _factionGames = new int[5];   // non-mirror only
        private readonly Dictionary<string, CardStat> _cards = new Dictionary<string, CardStat>();
        private long _manualEvolvesFirst, _manualEvolvesSecond, _freeEvolves;
        private long _firstEvolveTurnSumFirst, _firstEvolveTurnCountFirst;
        private long _firstEvolveTurnSumSecond, _firstEvolveTurnCountSecond;

        private sealed class CardStat
        {
            public int MatchesPlayedIn, WinsWhenPlayed, PlayCount, EvolveCount, MatchesEvolvedIn, WinsWhenEvolved;
        }

        private static int Idx(Faction f) { return (int)f; } // enum order matches Factions[]

        public void Record(Faction row, Faction col, bool rowFirst, Program.MatchOutcome o)
        {
            _matches++;
            _playerTurns += o.PlayerTurns;
            _winnerTurns += o.WinnerTurnNumber;
            _capHits += o.ActionCapHits;
            _cellGames[Idx(row), Idx(col)]++;
            int firstSeat = rowFirst ? 0 : 1;
            if (o.WinnerSeat < 0)
            {
                _draws++;
                _cellDraws[Idx(row), Idx(col)]++;
            }
            else
            {
                _winnerHp += o.WinnerLeaderHealth;
                if (o.WinnerSeat == firstSeat) _firstWins++; else _secondWins++;
                Faction winnerFaction = o.WinnerSeat == 0 ? row : col;
                // Mirror cells report the first player's win rate (row == col).
                if (row == col)
                {
                    if (o.WinnerSeat == firstSeat) _cellWins[Idx(row), Idx(col)]++;
                }
                else if (winnerFaction == row) _cellWins[Idx(row), Idx(col)]++;
                if (row != col)
                {
                    _factionWins[Idx(winnerFaction)]++;
                    _factionGames[Idx(row)]++;
                    _factionGames[Idx(col)]++;
                }
            }
            _manualEvolvesFirst += o.ManualEvolves[firstSeat];
            _manualEvolvesSecond += o.ManualEvolves[1 - firstSeat];
            _freeEvolves += o.FreeEvolves[0] + o.FreeEvolves[1];
            if (o.FirstEvolveTurn[firstSeat] > 0)
            {
                _firstEvolveTurnSumFirst += o.FirstEvolveTurn[firstSeat];
                _firstEvolveTurnCountFirst++;
            }
            if (o.FirstEvolveTurn[1 - firstSeat] > 0)
            {
                _firstEvolveTurnSumSecond += o.FirstEvolveTurn[1 - firstSeat];
                _firstEvolveTurnCountSecond++;
            }
            for (int seat = 0; seat < 2; seat++)
            {
                bool won = o.WinnerSeat == seat;
                foreach (string id in o.PlayedBySeat[seat])
                {
                    CardStat s = Get(id);
                    s.MatchesPlayedIn++;
                    if (won) s.WinsWhenPlayed++;
                    s.PlayCount += o.PlayCountBySeat[seat][id];
                }
                foreach (KeyValuePair<string, int> kv in o.EvolveCountBySeat[seat])
                {
                    CardStat s = Get(kv.Key);
                    s.EvolveCount += kv.Value;
                    s.MatchesEvolvedIn++;
                    if (won) s.WinsWhenEvolved++;
                }
            }
        }

        private CardStat Get(string id)
        {
            if (!_cards.TryGetValue(id, out CardStat s))
            {
                s = new CardStat();
                _cards[id] = s;
            }
            return s;
        }

        private static string F(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }
        private static string Pct(int num, int den) { return den == 0 ? "null" : F(100.0 * num / den); }

        public string ToJson(int matchesPerCell, ulong seed)
        {
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"matchesPerCell\": " + matchesPerCell + ", \"seed\": " + seed + ",");
            sb.AppendLine("  \"totalMatches\": " + _matches + ", \"draws\": " + _draws
                          + ", \"actionCapHits\": " + _capHits + ",");
            sb.AppendLine("  \"firstPlayerWins\": " + _firstWins + ", \"secondPlayerWins\": " + _secondWins + ",");
            sb.AppendLine("  \"firstPlayerWinPct\": " + Pct(_firstWins, _firstWins + _secondWins) + ",");
            sb.AppendLine("  \"avgPlayerTurns\": " + F((double)_playerTurns / _matches) + ",");
            sb.AppendLine("  \"avgWinnerTurnNumber\": " + F((double)_winnerTurns / _matches) + ",");
            int decisive = _firstWins + _secondWins;
            sb.AppendLine("  \"avgWinnerLeaderHealth\": " + (decisive > 0 ? F((double)_winnerHp / decisive) : "0") + ",");
            sb.AppendLine("  \"avgManualEvolvesFirst\": " + F((double)_manualEvolvesFirst / _matches)
                          + ", \"avgManualEvolvesSecond\": " + F((double)_manualEvolvesSecond / _matches)
                          + ", \"freeEvolvesTotal\": " + _freeEvolves + ",");
            sb.AppendLine("  \"avgFirstEvolveTurnFirst\": "
                          + (_firstEvolveTurnCountFirst > 0 ? F((double)_firstEvolveTurnSumFirst / _firstEvolveTurnCountFirst) : "0")
                          + ", \"avgFirstEvolveTurnSecond\": "
                          + (_firstEvolveTurnCountSecond > 0 ? F((double)_firstEvolveTurnSumSecond / _firstEvolveTurnCountSecond) : "0") + ",");
            string[] names = { "Solara", "Umbral", "Sylvan", "Pyroclast", "Astral" };
            sb.AppendLine("  \"factionWinPctNonMirror\": {");
            for (int i = 0; i < 5; i++)
            {
                sb.AppendLine("    \"" + names[i] + "\": " + Pct(_factionWins[i], _factionGames[i])
                              + (i < 4 ? "," : ""));
            }
            sb.AppendLine("  },");
            sb.AppendLine("  \"matrixRowWinPct\": {");
            for (int i = 0; i < 5; i++)
            {
                var cells = new List<string>();
                for (int j = 0; j < 5; j++)
                {
                    cells.Add(Pct(_cellWins[i, j], _cellGames[i, j] - _cellDraws[i, j]));
                }
                sb.AppendLine("    \"" + names[i] + "\": [" + string.Join(", ", cells) + "]" + (i < 4 ? "," : ""));
            }
            sb.AppendLine("  },");
            sb.AppendLine("  \"matrixDraws\": {");
            for (int i = 0; i < 5; i++)
            {
                var cells = new List<string>();
                for (int j = 0; j < 5; j++) cells.Add(_cellDraws[i, j].ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("    \"" + names[i] + "\": [" + string.Join(", ", cells) + "]" + (i < 4 ? "," : ""));
            }
            sb.AppendLine("  },");
            var ids = new List<string>(_cards.Keys);
            ids.Sort(StringComparer.Ordinal);
            sb.AppendLine("  \"cards\": {");
            for (int k = 0; k < ids.Count; k++)
            {
                CardStat s = _cards[ids[k]];
                sb.AppendLine("    \"" + ids[k] + "\": {\"matchesPlayedIn\": " + s.MatchesPlayedIn
                    + ", \"winPctWhenPlayed\": " + Pct(s.WinsWhenPlayed, s.MatchesPlayedIn)
                    + ", \"playCount\": " + s.PlayCount
                    + ", \"evolveCount\": " + s.EvolveCount
                    + ", \"matchesEvolvedIn\": " + s.MatchesEvolvedIn
                    + ", \"winPctWhenEvolved\": " + Pct(s.WinsWhenEvolved, s.MatchesEvolvedIn) + "}"
                    + (k < ids.Count - 1 ? "," : ""));
            }
            sb.AppendLine("  }");
            sb.AppendLine("}");
            return sb.ToString();
        }
    }
}
