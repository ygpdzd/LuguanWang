using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using LuguanWang.Game;

namespace LuguanWang.Ui.Codex
{
    internal sealed partial class StatsWindow
    {
        // A derived, local-only index. Never modify or upload the user's original documents.
        internal static string IndexFile(string file) => Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "LuguanWang", "rounds", Path.GetFileName(file));
        private sealed record IndexEntry(string StartedAt, string Hero, int Player, long Length, List<TurnDoc> Rounds, string[] Parts,
            List<IndexedTriple> Triples = null);
        private sealed record IndexedTriple(int Turn, int CheckId, StepDoc Result);

        private static int TripleAnchor(TurnDoc turn, IndexedTriple triple) => turn.Steps?.FindIndex(s =>
            s.Action == "trigger" && s.CardId == "TB_BaconShop_3ofKindChecke" && s.EntityId == triple.CheckId &&
            s.PlayerId == triple.Result.PlayerId && s.At == triple.Result.At) ?? -1;

        // Read only verified seat summaries for the overlay. Skip the potentially large event lists.
        private sealed record FormationIndex(string StartedAt, string Hero, int Player, long Length, List<IndexedFormation> Rounds, string[] Parts);
        private sealed record IndexedFormation(int Turn, List<CombatPlayerSnapshotDoc> Opening);
        internal static void ApplyIndexedFormation(FileInfo file, Match.HistoryScoreboard.Result result, int seat)
        {
            string path = IndexFile(file.Name);
            if (!File.Exists(path)) return;
            try
            {
                using var stream = File.OpenRead(path);
                var index = JsonSerializer.Deserialize<FormationIndex>(stream);
                if (index?.Rounds == null || index.StartedAt != result.StartedAt || index.Hero != result.Hero ||
                    index.Player != seat || index.Length != file.Length) return;
                result.Duos |= index.Rounds.Any(t => t.Opening?.Any(s => s.Teammate) == true);
                // RestoreRounds already incorporates overlapping fragments. Use the
                // same first turn so the summary doesn't merge them a second time.
                if (index.Parts is {Length:>0} && ReadFragment(file.FullName) is {Turns.Count:>0} restored)
                {
                    result.RestoredPart=DescribePart(restored);
                    result.Actions=restored.Turns.Sum(t=>t.Steps?.Count??0);
                }
                var last = index.Rounds.FirstOrDefault(t => t.Turn == result.Turn);
                var own = last?.Opening?.FirstOrDefault(s => s.Local && !s.Teammate && s.PlayerId == seat);
                if (own?.Board == null)
                {
                    if (result.Duos) { result.UnknownOwner = true; result.Board.Clear(); }
                    return;
                }
                result.UnknownOwner = false;
                result.Board = own.Board.Select(m => new Match.HistoryScoreboard.Minion { CardId = m.CardId, Golden = m.Golden,
                    Attack = m.Attack, Health = m.Health, Position = m.Position, Keywords = m.Keywords ?? new() }).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        }

        private static bool Overlap(GameDoc earlier, GameDoc later)
        {
            if (earlier == null || earlier.Final || earlier.Hero != later.Hero || earlier.LocalPlayerId != later.LocalPlayerId ||
                earlier.Turns?.Count is not > 0 || later.Turns?.Count is not > 0) return false;
            var end = earlier.Turns[^1];
            var start = later.Turns[0];
            if (start.Turn < end.Turn || start.Turn > end.Turn + 1 || end.Steps == null || start.Steps == null) return false;
            static IEnumerable<(string At, int Entity, string Card, string Action)> Keys(TurnDoc t) => t.Steps
                .Where(x => !string.IsNullOrEmpty(x.At) && x.EntityId > 0).Select(x => (x.At, x.EntityId, x.CardId, x.Action));
            return Keys(end).Intersect(Keys(start)).Take(8).Count() == 8;
        }

        private static void Join(GameDoc game, GameDoc part)
        {
            // Keep the later file's overlapping turn. Do not duplicate its triggers.
            game.Turns.InsertRange(0, part.Turns.Where(t => t.Turn < game.Turns[0].Turn).ToList());
            if (part.Opponents != null)
            {
                game.Opponents ??= new();
                game.Opponents.AddRange(part.Opponents.Where(x => !game.Opponents.Any(y => x.Turn == y.Turn)).ToList());
            }
        }
        private static void RestoreRounds(GameDoc game, string file)
        {
            if (game.Turns.All(t => t.Opening != null)) return;
            try
            {
                string path = IndexFile(file);
                if (!File.Exists(path)) return;
                var index = JsonSerializer.Deserialize<IndexEntry>(File.ReadAllBytes(path));
                if (index == null || index.StartedAt != game.StartedAt || index.Hero != game.Hero ||
                    index.Player != game.LocalPlayerId || index.Length != new FileInfo(file).Length) return;
                foreach (string part in index.Parts ?? Array.Empty<string>())
                {
                    if (Path.GetFileName(part) != part || !part.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) break;
                    var prior = JsonSerializer.Deserialize<GameDoc>(File.ReadAllBytes(Path.Combine(GamesDir(), part)));
                    if (!Overlap(prior, game)) break;
                    Join(game, prior);
                }
                foreach (var t in game.Turns.Where(t => t.Opening == null))
                {
                    var match = index.Rounds?.FirstOrDefault(x => x.Turn == t.Turn);
                    if (match?.Opening == null)
                    {
                        // A reconnect may leave only the recruit phase. Restore only
                        // the confirmed result at its matching check; keep the rest intact.
                        foreach (var triple in index.Triples?.Where(x => x.Turn == t.Turn) ?? Enumerable.Empty<IndexedTriple>())
                        {
                            if (triple.Result?.Action != "triple" || triple.Result.PlayerId != game.LocalPlayerId) continue;
                            int anchor = TripleAnchor(t, triple);
                            if (anchor >= 0 && !t.Steps.Any(s => s.Action == "triple" && s.EntityId == triple.Result.EntityId))
                                t.Steps.Insert(anchor + 1, triple.Result);
                        }
                        continue;
                    }
                    if (match.Steps?.Count > 0) t.Steps = match.Steps;
                    t.Opening = match.Opening;
                    t.OpponentSeat = match.OpponentSeat;
                    t.Result ??= match.Result;
                    t.CombatDamage ??= match.CombatDamage;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        }

        internal static int IndexRounds(string powerLog, string outputDirectory = null)
        {
            if (!File.Exists(powerLog) || !Directory.Exists(GamesDir())) return 1;
            string session = Directory.GetParent(Path.GetFullPath(powerLog)).Name;
            if (!DateTime.TryParseExact(session, "'Hearthstone_'yyyy_MM_dd_HH_mm_ss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var start)) return 1;
            var parts = new Dictionary<string, List<string>>();
            var records = Directory.EnumerateFiles(GamesDir(), "*.json").OrderBy(file => file, StringComparer.Ordinal)
                .Select(file => (file, game: ReadGame(file, useIndex: false)))
                .Where(x => x.game?.LocalPlayerId > 0 && x.game.Turns != null && DateTime.TryParse(x.game.StartedAt, out var t)
                    && t >= start.AddMinutes(-2) && t < start.AddDays(1) && x.game.Turns.Any(r => r.Opening == null && r.Steps?.Any(s => s.At != null) == true)).ToList();
            if (records.Count == 0) { Console.WriteLine("No matching history files"); return 0; }
            var files = Directory.EnumerateFiles(GamesDir(), "*.json").OrderBy(file => file, StringComparer.Ordinal).ToList();
            foreach (var (file, game) in records)
            {
                parts[file] = new();
                for (int i = files.IndexOf(file) - 1; i >= 0 && game.Turns[0].Turn > 1; i--)
                {
                    GameDoc prior;
                    try { prior = JsonSerializer.Deserialize<GameDoc>(File.ReadAllBytes(files[i])); }
                    catch (JsonException) { break; }
                    if (!Overlap(prior, game)) break;
                    parts[file].Add(Path.GetFileName(files[i]));
                    Join(game, prior);
                }
            }
            using var parser = new PowerLogTailer(null, captureCombat: true);
            var log = parser.CombatHistory;
            var actions = new Dictionary<int, List<PowerLogTailer.Event>>();
            var times = new Dictionary<int, HashSet<string>>();
            var updated = new HashSet<string>();
            var triples = new Dictionary<string, List<IndexedTriple>>();
            int round = 0, matched = 0;
            void Flush()
            {
                foreach (var (file, game) in records)
                {
                    var when = parts[file].Count > 0 && DateTime.TryParseExact(Path.GetFileNameWithoutExtension(parts[file][^1]),
                        "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first)
                        ? first : DateTime.Parse(game.StartedAt, CultureInfo.InvariantCulture);
                    foreach (var turn in game.Turns)
                    {
                        if (turn.Opening != null || turn.Steps == null) continue;
                        if (actions.TryGetValue(turn.Turn, out var shop))
                        {
                            foreach (var upgrade in shop.Where(e => e.Kind == "triple" && e.Player == game.LocalPlayerId))
                            {
                                var check = shop.FirstOrDefault(e => e.Kind == "trigger" && e.CardId == "TB_BaconShop_3ofKindChecke" &&
                                    e.Player == upgrade.Player && e.At == upgrade.At);
                                if (check == null) continue;
                                var entry = new IndexedTriple(turn.Turn, check.EntityId, new StepDoc { Action = "triple", Phase = "recruit",
                                    EntityId = upgrade.EntityId, PlayerId = upgrade.Player, CardId = upgrade.CardId, At = upgrade.At.ToString("HH:mm:ss.fff"),
                                    Tag = upgrade.Tag, NewValue = upgrade.NewValue });
                                if (TripleAnchor(turn, entry) < 0) continue;
                                if (!triples.TryGetValue(file, out var list)) triples[file] = list = new();
                                list.Add(entry);
                                updated.Add(file);
                            }
                        }
                        if (!times.TryGetValue(turn.Turn, out var stamps)) continue;
                        // Some fights arrive entirely in a single packet. In that case require a
                        // matching set of distinct card/entity pairs in that exact millisecond.
                        if (turn.Steps.Where(s => s.At != null && stamps.Contains(s.At)).Select(s => s.At).Distinct().Take(2).Count() < 2)
                        {
                            if (!actions.TryGetValue(turn.Turn, out var packet)) continue;
                            var keys = packet.Where(e => e.GameTurn % 2 == 0 && e.EntityId > 0 && !string.IsNullOrEmpty(e.CardId))
                                .Select(e => (e.At.ToString("HH:mm:ss.fff"), e.EntityId, e.CardId, e.Kind));
                            if (turn.Steps.Select(s => (s.At, s.EntityId, s.CardId, s.Action)).Intersect(keys)
                                .Select(k => k.Item2).Distinct().Take(5).Count() < 5) continue;
                        }
                        var result = new PlayRecorder.TurnLine { Turn = turn.Turn };
                        log.ApplyRound(result, game.LocalPlayerId, game.Hero, when);
                        if (result.Opening == null || !result.Opening.Any(s => s.Local && s.Hero == game.Hero)) continue;
                        turn.Opening = JsonSerializer.Deserialize<List<CombatPlayerSnapshotDoc>>(JsonSerializer.SerializeToUtf8Bytes(result.Opening));
                        if (actions.TryGetValue(turn.Turn, out var raw) && raw.Any(e => e.GameTurn % 2 == 1) && raw.Any(e => e.GameTurn % 2 == 0))
                        {
                            var costs = turn.Steps.Where(s => s.Cost > 0).ToLookup(s => (s.EntityId, s.Action));
                            var events = raw.Select(e => PlayRecorder.LoggedStep(e, game.LocalPlayerId, false)).Where(s => s != null).ToList();
                            foreach (var step in events) step.Cost = costs[(step.EntityId, step.Action)].FirstOrDefault()?.Cost ?? 0;
                            turn.Steps = JsonSerializer.Deserialize<List<StepDoc>>(JsonSerializer.SerializeToUtf8Bytes(events));
                        }
                        turn.OpponentSeat = result.OpponentSeat;
                        turn.Result = result.Result;
                        turn.CombatDamage = result.CombatDamage;
                        updated.Add(file);
                        matched++;
                    }
                }
                times.Clear(); actions.Clear(); round = 0;
            }
            const string channel = "GameState.DebugPrintPower() - ";
            const string turnTag = "TAG_CHANGE Entity=GameEntity tag=TURN value=";
            foreach (var line in File.ReadLines(powerLog))
            {
                int p = line.IndexOf(channel, StringComparison.Ordinal);
                if (p < 0) { parser.ReadRoster(line); continue; }
                if (p < 18 || !TimeSpan.TryParse(line.AsSpan(2, 16), CultureInfo.InvariantCulture, out var clock)) continue;
                var at = start.Date.Add(clock);
                if (at < start.AddHours(-12)) at = at.AddDays(1);
                string text = line[(p + channel.Length)..].Trim();
                if (text == "CREATE_GAME") Flush();
                if (text.StartsWith(turnTag, StringComparison.Ordinal) && int.TryParse(text[turnTag.Length..], out int n))
                    round = n % 2 == 0 ? n / 2 : 0;
                if (round > 0 && (text.StartsWith("BLOCK_START ", StringComparison.Ordinal) || text.StartsWith("TAG_CHANGE ", StringComparison.Ordinal)))
                {
                    if (!times.TryGetValue(round, out var stamps)) times[round] = stamps = new();
                    stamps.Add(line.Substring(2, 12));
                }
                parser.ReadLine(text, at);
                while (parser.Events.TryDequeue(out var e))
                {
                    if (e.GameTurn <= 0) continue;
                    int number = (e.GameTurn + 1) / 2;
                    if (!actions.TryGetValue(number, out var list)) actions[number] = list = new();
                    list.Add(e);
                }
            }
            Flush();
            foreach (var (file, game) in records.Where(x => updated.Contains(x.file)))
            {
                var rounds = game.Turns.Where(t => t.Opening != null).Select(t => new TurnDoc { Turn = t.Turn,
                    Steps = t.Steps?.Any(s => s.Phase != null) == true ? t.Steps : null, Opening = t.Opening, OpponentSeat = t.OpponentSeat, Result = t.Result, CombatDamage = t.CombatDamage }).ToList();
                var entry = new IndexEntry(game.StartedAt, game.Hero, game.LocalPlayerId, new FileInfo(file).Length, rounds, parts[file].ToArray(),
                    triples.GetValueOrDefault(file)?.Where(x => !rounds.Any(t => t.Turn == x.Turn)).ToList());
                var path = string.IsNullOrWhiteSpace(outputDirectory) ? IndexFile(file) : Path.Combine(outputDirectory, Path.GetFileName(file));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path + ".tmp", JsonSerializer.SerializeToUtf8Bytes(entry));
                File.Move(path + ".tmp", path, true);
            }
            Console.WriteLine($"Indexed {matched} rounds in {updated.Count} records");
            return 0;
        }
    }
}
