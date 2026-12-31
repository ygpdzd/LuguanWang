using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LuguanWang.Ui.Codex
{
    internal sealed partial class StatsWindow
    {
        internal static void CheckReconnectForTest(string directory)
        {
            System.IO.Directory.CreateDirectory(directory);
            void Record(int minute, int turn, bool final, int? after, string opponent, params int[] events)
            {
                var players = new[] { "A", "B", "C", opponent }.Select((hero, i) => new { PlayerId = i + 1, Hero = hero });
                var steps = events.Select(id => new { At = $"21:09:{id:00}.123", Action = "sold", EntityId = id, PlayerId = 5 });
                var json = System.Text.Json.JsonSerializer.Serialize(new {
                    startedAt = $"2026-12-15 21:{minute:00}:00", hero = "TB_BaconShop_HERO_10", localPlayerId = 5,
                    duos = true, final, place = 4, ratingAfter = after, ratingChange = after.HasValue ? -77 : (int?)null,
                    turns = new[] { new { Turn = turn, Steps = steps } }, opponents = new[] { new { turn, players } }
                });
                System.IO.File.WriteAllText(System.IO.Path.Combine(directory, minute + ".json"), json);
            }
            Record(1, 6, true, null, "D", 1);
            Record(10, 7, false, 5767, "D", 2, 3, 3);
            if (new Match.HistoryScoreboard().Read(directory).Recent.Count != 0 ||
                ReadMatches(System.IO.Directory.EnumerateFiles(directory, "*.json")).Count != 0)
                throw new InvalidOperationException("Reconnected game counted before the final result");
            Record(13, 7, true, 5767, "D", 3, 3, 4);
            Record(15, 7, true, null, "E", 5); // Three matching opponents, one different.
            Record(25, 1, true, null, "E", 6); // Same hero, new game.
            var rows = new Match.HistoryScoreboard().Read(directory).Recent;
            var games = ReadMatches(System.IO.Directory.EnumerateFiles(directory, "*.json"));
            if (rows.Count != 3 || games.Count != 3 || rows[^1].Files.Length != 3 || games[^1].Rating.Change != -77 ||
                games[^1].Turns.Count != 2 || !games[^1].Turns[^1].Steps.Select(s => s.EntityId).SequenceEqual(new[] { 2, 3, 3, 4 }))
                throw new InvalidOperationException("Reconnect lost events, duplicated results or merged unrelated games");
        }

        private static HistoryPart DescribePart(GameDoc g)
        {
            DateTime.TryParse(g.StartedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var start);
            var roster = HistoryPart.Roster((g.Opponents ?? new()).SelectMany(t => t.Players ?? new())
                .Select(p => (p.PlayerId, p.Hero)));
            return new HistoryPart(start, g.Hero, g.Duos, g.LocalPlayerId, g.Turns?.FirstOrDefault()?.Turn ?? 0,
                LastTurn(g), g.Final, g.Rating, roster);
        }

        // Work on freshly deserialized fragments, before PrepareHistory rewrites steps
        // into action trees. The user's original JSON and local indexes stay intact.
        private static GameDoc MergeMatch(List<GameDoc> parts)
        {
            var game = parts[^1];
            if (parts.Count == 1) return game;
            var rated = parts.LastOrDefault(p => p.Rating.After.HasValue) ?? game;
            game.RatingBefore = rated.Rating.Before;
            game.RatingAfter = rated.Rating.After;
            game.RatingChange = rated.Rating.Change;
            foreach(var part in parts) foreach(var turn in part.Turns??[]) turn.ArchiveStart=part.StartedAt;
            game.StartedAt = parts[0].StartedAt;
            game.ReplayId ??= parts.LastOrDefault(p => !string.IsNullOrEmpty(p.ReplayId))?.ReplayId;
            game.LastTurn = parts.Max(LastTurn);
            game.Turns = parts.SelectMany(p => p.Turns ?? new()).GroupBy(t => t.Turn)
                .OrderBy(group => group.Key).Select(group => group.Aggregate(MergeTurn)).ToList();
            game.Opponents = parts.SelectMany(p => p.Opponents ?? new()).GroupBy(o => o.Turn)
                .OrderBy(g => g.Key).Select(g => new OpponentTurnDoc
                {
                    Turn = g.Key,
                    Players = g.SelectMany(o => o.Players ?? new()).GroupBy(p => p.PlayerId).Select(seat =>
                    {
                        var latest = seat.Last();
                        latest.Board ??= seat.LastOrDefault(p => p.Board?.Count > 0)?.Board;
                        latest.Triples ??= seat.LastOrDefault(p => p.Triples.HasValue)?.Triples;
                        if (latest.Tier <= 0) latest.Tier = seat.Max(p => p.Tier);
                        return latest;
                    }).ToList()
                }).ToList();
            return game;
        }

        private static TurnDoc MergeTurn(TurnDoc earlier, TurnDoc later)
        {
            if(later.Opening?.Count>0) earlier.ArchiveStart=later.ArchiveStart;
            earlier.Steps = MergeSteps(earlier.Steps, later.Steps);
            earlier.Combat = AppendFrames(earlier.Combat, later.Combat, x => x.At);
            earlier.Snapshots = AppendFrames(earlier.Snapshots, later.Snapshots, x => x.At);
            earlier.Result = later.Result ?? earlier.Result;
            earlier.CombatDamage = later.CombatDamage ?? earlier.CombatDamage;
            if (later.OpponentSeat > 0) earlier.OpponentSeat = later.OpponentSeat;
            if ((later.Opening?.Count ?? 0) > (earlier.Opening?.Count ?? 0)) earlier.Opening = later.Opening;
            earlier.RecruitBoard = later.RecruitBoard ?? earlier.RecruitBoard;
            return earlier;
        }

        private static List<T> AppendFrames<T>(List<T> first, List<T> second, Func<T, string> at)
        {
            if (first == null || first.Count == 0) return second;
            if (second == null || second.Count == 0) return first;
            var seen = first.Select(at).Where(x => !string.IsNullOrEmpty(x)).ToHashSet();
            first.AddRange(second.Where(x => !seen.Contains(at(x))));
            return first;
        }

        private static List<StepDoc> MergeSteps(List<StepDoc> first, List<StepDoc> second)
        {
            if (first == null || first.Count == 0) return second;
            if (second == null || second.Count == 0) return first;
            // Reopening the game can replay a whole log packet. Subtract only the
            // copies observed in the earlier file, preserving repeats inside a packet.
            static object Key(StepDoc s) => (s.At, s.Phase, s.Action, s.PlayerId, s.CardId, s.EntityId,
                s.TargetEntityId, s.TargetCardId, s.EffectCardId, s.Tag, s.OldValue, s.NewValue);
            var counts = first.Where(s => !string.IsNullOrEmpty(s.At)).GroupBy(Key).ToDictionary(g => g.Key, g => g.Count());
            int offset = first.Max(s => s.Chain);
            foreach (var step in second)
            {
                var key = Key(step);
                if (counts.TryGetValue(key, out int n) && n > 0) { counts[key] = n - 1; continue; }
                // The log parser restarts its action counter when the client restarts.
                if (step.Chain > 0) step.Chain += offset;
                first.Add(step);
            }
            return first;
        }
    }
}
