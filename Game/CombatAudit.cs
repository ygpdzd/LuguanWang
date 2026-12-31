using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using LuguanWang.Diag;

namespace LuguanWang.Game
{
    internal sealed record LiveOdds(int Exchange, int Revision, int Controller, int Seat, int Opponent,
        CombatEstimate Odds, bool Approximate);

    // One per exchange. Log reads may finish before the HUD has even started simulating.
    internal sealed class CombatAudit
    {
        private sealed record Forecast(CombatOpening Frame, int Controller, CombatEstimate Estimate,
            int Seed, CombatTribe Tribes, bool TierKnown);
        private readonly Dictionary<int, Forecast> _forecasts = new();
        // Only results actually rendered by the HUD. A reconstructed blind
        // forecast used by Compare is not a prediction that the player saw.
        private readonly Dictionary<int, LiveOdds> _shown = new();

        internal void Displayed(CombatOpening frame, int controller, CombatEstimate odds, bool approximate)
        {
            var home=frame.Sides.Single(s=>s.Controller==controller);
            var away=frame.Sides.Single(s=>s.Controller!=controller);
            lock (_shown)
                _shown[frame.Revision]=new(frame.Exchange,frame.Revision,controller,home.Seat,away.Seat,odds,approximate);
        }

        internal LiveOdds[] DisplayHistory(int local)
        {
            lock (_shown)
                return _shown.Values.Where(x=>x.Controller==local).OrderBy(x=>x.Revision).ToArray();
        }

        private int _winner;
        private int? _damage;
        private static readonly object FileGate = new();

        internal bool HasInitial { get { lock (_forecasts) return _forecasts.ContainsKey(0); } }

        internal void ObserveRelay(CombatOpening previous, CombatOpening next)
        {
            if (!previous.Duos || previous.Match != next.Match || previous.Round != next.Round ||
                next.Exchange != previous.Exchange + 1) return;
            var survivors = next.Sides.Where(s => s.Continuing).ToArray();
            if (survivors.Length != 1 || survivors[0].Minions.Count == 0 ||
                !previous.Sides.Any(s => s.Controller == survivors[0].Controller && s.Seat == survivors[0].Seat)) return;
            Observe(survivors[0].Controller, null);
        }

        internal void Observe(int winner, int? damage)
        {
            lock (_forecasts)
            {
                if (_winner != 0 || winner <= 0) return;
                _winner = winner;
                _damage = damage;
                foreach (var forecast in _forecasts.Values) Compare(forecast);
            }
        }

        internal void Predict(CombatOpening frame, int controller, CombatEstimate estimate, int seed, CombatTribe tribes, bool tierKnown)
        {
            if (estimate.Samples < 500 || estimate.Uncertain != 0) return;
            lock (_forecasts)
            {
                var forecast = new Forecast(frame, controller, estimate, seed, tribes, tierKnown);
                if (_forecasts.TryAdd(frame.Revision, forecast) && _winner > 0) Compare(forecast);
            }
        }

        private void Compare(Forecast f)
        {
            var frame = f.Frame;
            if (!frame.Sides.Any(s => s.Controller == _winner) || frame.Sides.Any(s => s.Ghost)) return;
            var r = f.Estimate;
            bool won = _winner == f.Controller;
            int count = won ? r.Wins : r.Losses;
            var range = won ? r.Dealt : r.Taken;
            var winningSide = frame.Sides.First(s => s.Controller == _winner);
            var losingSide = frame.Sides.First(s => s.Controller != _winner);
            bool damageKnown = CombatOpening.DamageKnown(winningSide, losingSide, frame.Duos);
            bool outside = damageKnown && _damage is int d && f.TierKnown && frame.Cap.HasValue && count > 0 &&
                (d < range.Min || d > range.Max);
            int winner = _winner;
            int? damage = _damage;
            _ = Task.Run(() => {
                Log.Write($"battle audit: match={frame.Match} round={frame.Round} exchange={frame.Exchange} revision={frame.Revision} winner={winner} controller={f.Controller} wtl={r.Wins}/{r.Ties}/{r.Losses} observed={count}/{r.Samples} damage={damage} outside={outside} damageKnown={damageKnown}");
                if (count != 0 && !outside) return;
                try
                {
                    var dir = Path.Combine(Path.GetDirectoryName(Log.Path), "CombatCases");
                    var json = JsonSerializer.Serialize(new { Reason = outside ? "damage-outside-sample" : "outcome-not-sampled", winner, damage, Forecast = f });
                    lock (FileGate)
                    {
                        Directory.CreateDirectory(dir);
                        var name = $"case-{DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}-{Guid.NewGuid():N}.json";
                        File.WriteAllText(Path.Combine(dir, name), json);
                        foreach (var old in Directory.EnumerateFiles(dir, "case-*.json").OrderDescending().Skip(50)) File.Delete(old);
                    }
                }
                catch (Exception e) { Log.Write("battle audit: " + e.Message); }
            });
        }
    }
}
