using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Deck;
using Aethercrown.Core.Import;
using Aethercrown.Core.Rules;

namespace Aethercrown.BalanceSim
{
    /// <summary>
    /// Archetype balance mode: builds one legal 40-card deck per sub-faction
    /// archetype (15 decks) and plays every unordered archetype pairing
    /// (including mirrors), alternating who goes first within each pairing.
    ///
    /// Deck recipe (identical shape for every archetype, so differences come
    /// from the cards, not the recipe): 3 copies of each focus sub-faction
    /// card, 2 copies of each other card of the faction, then a fixed Neutral
    /// package filling to 40. With a 3-card focus that is 9 + 14 + 17 Neutral;
    /// with a 4-card focus, 12 + 12 + 16 Neutral.
    /// </summary>
    internal static class ArchetypeSim
    {
        internal sealed class ArchetypeDeck
        {
            public Faction Faction;
            public SubFaction SubFaction;
            public List<string> Deck;
            public string Name => Faction + "/" + SubFaction;
        }

        private static readonly SubFaction[][] SubFactionsByFaction =
        {
            new[] { SubFaction.DawnbladeVanguard, SubFaction.AegisCitadel, SubFaction.RadiantChoir },
            new[] { SubFaction.OssuaryLegion, SubFaction.CrimsonCourt, SubFaction.GrimHarvest },
            new[] { SubFaction.FaeZephyr, SubFaction.GrovebornTitans, SubFaction.ThornweaverCircle },
            new[] { SubFaction.CinderwingBrood, SubFaction.EmberforgeArsenal, SubFaction.ObsidianVanguard },
            new[] { SubFaction.StarweaverOrder, SubFaction.ClockworkFoundry, SubFaction.ChronoSpire }
        };

        private static readonly Faction[] Factions =
        {
            Faction.Solara, Faction.Umbral, Faction.Sylvan, Faction.Pyroclast, Faction.Astral
        };

        // 17-card Neutral package; the last card is dropped for 4-card-focus decks.
        private static readonly string[] NeutralPackage =
        {
            "NEU_001", "NEU_001", "NEU_001", "NEU_002", "NEU_002", "NEU_002",
            "NEU_003", "NEU_003", "NEU_003", "NEU_004", "NEU_004",
            "NEU_005", "NEU_005", "NEU_006", "NEU_006", "NEU_007", "NEU_008"
        };

        internal static List<ArchetypeDeck> BuildArchetypeDecks(CardDatabase db)
        {
            var decks = new List<ArchetypeDeck>();
            for (int f = 0; f < Factions.Length; f++)
            {
                foreach (SubFaction sub in SubFactionsByFaction[f])
                {
                    var deck = new List<string>(40);
                    foreach (CardData card in db.GetByFaction(Factions[f], includeTokens: false))
                    {
                        int copies = card.SubFaction == sub ? 3 : 2;
                        for (int c = 0; c < copies; c++) deck.Add(card.CardId);
                    }
                    int neutralCount = 40 - deck.Count;
                    for (int n = 0; n < neutralCount; n++) deck.Add(NeutralPackage[n]);
                    decks.Add(new ArchetypeDeck { Faction = Factions[f], SubFaction = sub, Deck = deck });
                }
            }
            return decks;
        }

        public static int Run(string[] args)
        {
            int matchesPerPair = int.Parse(Program.GetArg(args, "--matches-per-pair", "22"),
                CultureInfo.InvariantCulture);
            ulong baseSeed = ulong.Parse(Program.GetArg(args, "--seed", "20261224"),
                CultureInfo.InvariantCulture);
            string csvPath = Program.GetArg(args, "--csv", Program.FindRepoFile("Docs/CARD_DATABASE.csv"));
            string outPath = Program.GetArg(args, "--out", "");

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

            List<ArchetypeDeck> decks = BuildArchetypeDecks(db);
            foreach (ArchetypeDeck d in decks)
            {
                DeckValidationResult v = DeckValidator.Validate(d.Faction, d.Deck, db);
                if (!v.IsValid || d.Deck.Count != 40)
                {
                    Console.Error.WriteLine("Deck for " + d.Name + " is illegal (" + d.Deck.Count + " cards):");
                    foreach (DeckValidationError e in v.Errors) Console.Error.WriteLine("  " + e);
                    return 1;
                }
                Console.WriteLine(d.Name + " deck: 40 cards, DeckValidator OK");
            }

            var stats = new ArchetypeStats(decks);
            var machine = new TurnPhaseMachine();
            int total = 0;
            for (int i = 0; i < decks.Count; i++)
            {
                for (int j = i; j < decks.Count; j++)
                {
                    for (int m = 0; m < matchesPerPair; m++)
                    {
                        bool iFirst = (m % 2 == 0);
                        ulong seed = baseSeed + (ulong)(total * 7919 + 17);
                        Program.MatchOutcome o = Program.PlayMatch(machine, db,
                            decks[i].Faction, decks[i].Deck, decks[j].Faction, decks[j].Deck,
                            iFirst, seed);
                        stats.Record(i, j, iFirst, o);
                        total++;
                    }
                }
                Console.WriteLine("archetype " + decks[i].Name + " done (" + total + " matches)");
            }

            string json = stats.ToJson(matchesPerPair, baseSeed);
            Console.WriteLine(json);
            if (outPath.Length > 0)
            {
                File.WriteAllText(outPath, json);
                Console.WriteLine("Wrote " + outPath);
            }
            return 0;
        }

        private sealed class ArchetypeStats
        {
            private readonly List<ArchetypeDeck> _decks;
            private int _total, _draws, _capHits, _firstWins;
            private long _playerTurns;
            private readonly int[] _archWins, _archGames, _archWinsVsOther, _archGamesVsOther;
            private readonly int[] _factionWins, _factionGames; // vs other factions only

            public ArchetypeStats(List<ArchetypeDeck> decks)
            {
                _decks = decks;
                _archWins = new int[decks.Count];
                _archGames = new int[decks.Count];
                _archWinsVsOther = new int[decks.Count];
                _archGamesVsOther = new int[decks.Count];
                _factionWins = new int[5];
                _factionGames = new int[5];
            }

            private static int FactionIndex(Faction f)
            {
                for (int i = 0; i < Factions.Length; i++) if (Factions[i] == f) return i;
                return -1;
            }

            public void Record(int i, int j, bool iFirst, Program.MatchOutcome o)
            {
                _total++;
                _playerTurns += o.PlayerTurns;
                _capHits += o.ActionCapHits;
                if (o.WinnerSeat < 0) { _draws++; return; }
                int firstSeat = iFirst ? 0 : 1;
                if (o.WinnerSeat == firstSeat) _firstWins++;
                int winner = o.WinnerSeat == 0 ? i : j;
                int loser = o.WinnerSeat == 0 ? j : i;
                _archWins[winner]++;
                _archGames[winner]++;
                _archGames[loser]++;
                if (_decks[i].Faction != _decks[j].Faction)
                {
                    _archWinsVsOther[winner]++;
                    _archGamesVsOther[winner]++;
                    _archGamesVsOther[loser]++;
                    _factionWins[FactionIndex(_decks[winner].Faction)]++;
                    _factionGames[FactionIndex(_decks[winner].Faction)]++;
                    _factionGames[FactionIndex(_decks[loser].Faction)]++;
                }
            }

            private static string Pct(int wins, int games)
            {
                return games == 0 ? "null"
                    : (100.0 * wins / games).ToString("0.0", CultureInfo.InvariantCulture);
            }

            public string ToJson(int matchesPerPair, ulong seed)
            {
                var sb = new StringBuilder();
                sb.Append("{\n");
                sb.Append("  \"mode\": \"archetypes\", \"matchesPerPair\": ").Append(matchesPerPair)
                  .Append(", \"seed\": ").Append(seed).Append(",\n");
                sb.Append("  \"totalMatches\": ").Append(_total)
                  .Append(", \"draws\": ").Append(_draws)
                  .Append(", \"actionCapHits\": ").Append(_capHits).Append(",\n");
                sb.Append("  \"firstPlayerWinPct\": ").Append(Pct(_firstWins, _total - _draws)).Append(",\n");
                sb.Append("  \"avgPlayerTurns\": ")
                  .Append(((double)_playerTurns / _total).ToString("0.0", CultureInfo.InvariantCulture))
                  .Append(",\n");
                sb.Append("  \"factionWinPctVsOtherFactions\": {");
                for (int f = 0; f < Factions.Length; f++)
                {
                    if (f > 0) sb.Append(", ");
                    sb.Append('"').Append(Factions[f]).Append("\": ")
                      .Append(Pct(_factionWins[f], _factionGames[f]));
                }
                sb.Append("},\n");
                sb.Append("  \"archetypeWinPctVsOtherFactions\": {\n");
                for (int i = 0; i < _decks.Count; i++)
                {
                    sb.Append("    \"").Append(_decks[i].Name).Append("\": ")
                      .Append(Pct(_archWinsVsOther[i], _archGamesVsOther[i]))
                      .Append(" (n=").Append(_archGamesVsOther[i]).Append(')');
                    sb.Append(i + 1 < _decks.Count ? ",\n" : "\n");
                }
                sb.Append("  }\n}");
                return sb.ToString();
            }
        }
    }
}
