using System;
using System.Collections.Generic;
using System.Linq;

namespace LuguanWang.Ui
{
    internal sealed record HistorySelection(string StartedAt, string Hero, bool Duos, string[] Files);

    // A lost client can leave multiple "final" files: place is also populated while
    // the match is running. Match by lobby identity, never just by hero or place.
    internal sealed record HistoryPart(DateTime Start, string Hero, bool Duos, int Seat, int First, int Last,
        bool Final, HistoryRating Rating, HashSet<(int Seat, string Hero)> Opponents)
    {
        internal static HashSet<(int, string)> Roster(IEnumerable<(int Seat, string Hero)> players) =>
            players.Where(p => p.Seat > 0 && !string.IsNullOrWhiteSpace(p.Hero) && p.Hero != "?" &&
                !p.Hero.Contains("KelThuzad", StringComparison.OrdinalIgnoreCase)).ToHashSet();

        private bool Continues(HistoryPart prior)
        {
            if (Seat <= 0 || Seat != prior.Seat || Hero != prior.Hero || Duos != prior.Duos ||
                Start <= prior.Start || Start - prior.Start > TimeSpan.FromMinutes(60) ||
                First <= 1 || prior.Last <= 0 || First < prior.Last || First > prior.Last + 1) return false;
            var matching = Opponents.Where(prior.Opponents.Contains).Select(p => p.Seat).ToHashSet();
            if (matching.Count < 3) return false;
            // Missing/ghost seats are normal, conflicting known heroes are not.
            return !Opponents.Any(p => !matching.Contains(p.Seat) && prior.Opponents.Any(q => q.Seat == p.Seat));
        }

        // Both the quick HUD and the detailed history use the same boundaries. An
        // unfinished segment can supply earlier turns but cannot create a result.
        internal static IEnumerable<List<T>> Completed<T>(IEnumerable<T> source, Func<T, HistoryPart> describe)
        {
            var groups = new List<List<(T Item, HistoryPart Part)>>();
            List<(T Item, HistoryPart Part)> group = null;
            foreach (var entry in source.Select(x => (Item: x, Part: describe(x))).OrderBy(x => x.Part.Start))
            {
                var p = entry.Part;
                if (group == null || !p.Continues(group[^1].Part) ||
                    p.Start - group[0].Part.Start > TimeSpan.FromMinutes(60) ||
                    group.Any(x => x.Part.Rating.After is int score && p.Rating.After is int next && score != next))
                {
                    // During a reconnect the hero field can briefly contain an enchantment.
                    if (!p.Final && (string.IsNullOrEmpty(p.Hero) || p.Hero == "?" || p.Hero.EndsWith("_Ench", StringComparison.OrdinalIgnoreCase)))
                        continue;
                    group = new();
                    groups.Add(group);
                }
                group.Add(entry);
            }
            for (int i = groups.Count - 1; i >= 0; i--)
            {
                var parts = groups[i];
                // A newer live fragment invalidates any provisional "final" before it.
                if (parts[^1].Part.Final) yield return parts.Select(x => x.Item).ToList();
            }
        }
    }
}
