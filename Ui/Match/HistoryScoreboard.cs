using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using LuguanWang.Art;
using LuguanWang.Data;
using LuguanWang.Ui.Codex;

namespace LuguanWang.Ui.Match
{
    /// <summary>Compact recent results with the fullest observed final combat formation.</summary>
    internal sealed class HistoryScoreboard
    {
        internal sealed class Minion
        {
            public string CardId;
            public int Attack, Health, Position;
            public bool Golden;
            public List<string> Keywords = new();
        }

        internal sealed class Result
        {
            public HistoryPart Part;
            internal HistoryPart RestoredPart;
            internal string[] Files;
            public string Hero, StartedAt;
            public int Place, Turn, Actions;
            public bool Duos, UnknownOwner;
            public HistoryRating Rating;
            public List<Minion> Board = new();
        }

        internal sealed record Snapshot(List<Result> Recent, int? Solo, int? Duos, string Key);
        private static readonly Dictionary<string, (long Written, long Length, long Index, Result Row)> _files =
            new(StringComparer.OrdinalIgnoreCase);
        private static readonly JsonSerializerOptions CacheOptions = new() { IncludeFields=true };
        private static readonly string CachePath = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),"LuguanWang","history-summary-v1.json");
        private static bool _loaded;
        private static void RestoreCache()
        {
            _loaded=true;
            if (!File.Exists(CachePath)) return;
            try
            {
                var saved=JsonSerializer.Deserialize<Dictionary<string,(long Written,long Length,long Index,Result Row)>>(
                    File.ReadAllBytes(CachePath),CacheOptions);
                if(saved==null) return;
                foreach(var (path,item) in saved)
                {
                    if(item.Row!=null)
                    {
                        if(item.Row.Part?.Opponents==null || item.Row.Board==null || item.Row.Place is <0 or >8) continue;
                        item.Row.Files=[path];
                    }
                    _files[path]=item;
                }
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException) { }
        }
        private static void PersistCache()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CachePath));
                var temp=CachePath+"."+Environment.ProcessId+".tmp";
                File.WriteAllBytes(temp,JsonSerializer.SerializeToUtf8Bytes(_files,CacheOptions));
                File.Move(temp,CachePath,true);
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException) { }
        }

        internal const double Width = 180;

        public static FrameworkElement Build(Snapshot snapshot, CardStore store, ArtLoader art,
            Action<HistorySelection> openDetail, Action<FrameworkElement> preview,
            int? solo, int? duos, out FrameworkElement header)
        {
            var panel = new StackPanel { MinWidth = 124 };
            var ratings = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            void Rating(string mode, int? rating)
            {
                var group = new StackPanel { Orientation = Orientation.Horizontal, Height = 27 };
                group.Children.Add(Text(mode, 11, Skin.Muted));
                var value = Text(rating?.ToString(CultureInfo.InvariantCulture) ?? "—", 17, Skin.Accent);
                value.Margin = new Thickness(4, 0, 0, 0);
                group.Children.Add(value);
                var fit = new Viewbox { Child = group, StretchDirection = StretchDirection.DownOnly,
                    Margin = new Thickness(3, 0, 3, 0) };
                ratings.Children.Add(fit);
            }
            Rating("单打", solo ?? snapshot.Solo);
            Rating("双打", duos ?? snapshot.Duos);
            header = ratings;
            if (snapshot.Recent.Count == 0)
                panel.Children.Add(Text("暂无战绩", 12, Skin.Muted, 34));
            foreach (Result result in snapshot.Recent)
            {
                var hero = store.ByExternalId(result.Hero) ?? art.ArtOnlyCard(result.Hero);
                var content = new StackPanel { Margin = new Thickness(3, 1, 1, 1) };
                var row = new DockPanel { Height = 28 };
                var place = Text("#" + result.Place, 14, result.Place == 1 ? Skin.Accent : Skin.Text);
                place.Width = 26;
                row.Children.Add(place);
                if (hero != null)
                {
                    var portrait = new ArtThumb(hero, art, 27, oval: true) { BorderThickness = new Thickness(0), Background = Brushes.Transparent };
                    void Fetched(int id)
                    {
                        if (id == hero.Id) portrait.Dispatcher.BeginInvoke(new Action(() =>
                        { if (portrait.IsLoaded) portrait.Refresh(); }));
                    }
                    portrait.Loaded += (_, _) => { art.Fetched += Fetched; portrait.Load(); };
                    portrait.Unloaded += (_, _) => { art.Fetched -= Fetched; portrait.Unload(); };
                    row.Children.Add(portrait);
                }
                var detail = Arrow("›", "查看详情", () => openDetail(new HistorySelection(result.StartedAt, result.Hero, result.Duos, result.Files)));
                DockPanel.SetDock(detail, Dock.Right);
                row.Children.Add(detail);
                var name = Text(hero?.Name ?? "未知英雄", 12, Skin.Text);
                row.SizeChanged += (_, _) =>
                {
                    bool narrow = row.ActualWidth < 146;
                    place.Width = narrow ? 22 : 26;
                    place.FontSize = narrow ? 12 : 14;
                    name.FontSize = narrow ? 10.5 : 12;
                    detail.Width = narrow ? 17 : 22;
                };
                name.TextAlignment = TextAlignment.Left;
                name.Margin = new Thickness(4, 0, 0, 0);
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                row.Children.Add(name);
                content.Children.Add(row);
                var scores = new DockPanel { Height = 19, Margin = new Thickness(6, 0, 9, 0) };
                var delta = new Viewbox { Child = Text(result.Rating.Delta, 15, result.Rating.Color),
                    MaxWidth = 45, StretchDirection = StretchDirection.DownOnly };
                DockPanel.SetDock(delta, Dock.Right);
                scores.Children.Add(delta);
                var mode = Text(result.Duos ? "双打" : "单打", 11, Skin.Muted);
                mode.Margin = new Thickness(0, 0, 7, 0);
                scores.Children.Add(mode);
                var points = result.Rating.After.HasValue ? Text(result.Rating.Score, 13, Skin.Text)
                    : Text(result.Turn > 0 ? $"{result.Turn} 回合" : "", 11, Skin.Muted);
                scores.Children.Add(new Viewbox { Child = points, StretchDirection = StretchDirection.DownOnly,
                    HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 3, 0) });
                content.Children.Add(scores);
                var line = new Border { Child = content, BorderThickness = new Thickness(0, 1, 0, 0),
                    BorderBrush = Skin.LineSoft, Background = Brushes.Transparent };
                FrameworkElement formation = null;
                line.MouseEnter += (_, _) =>
                {
                    line.Background = Skin.Alpha(Colors.White, 0x17);
                    if (result.UnknownOwner) preview(formation ??= Skin.Label("旧双打记录未区分本人和队友", 13, Skin.Text));
                    else if (result.Board.Count > 0) preview(formation ??= BuildFormation(result, store, art));
                };
                line.MouseLeave += (_, _) =>
                {
                    line.Background = Brushes.Transparent;
                    if (formation != null) preview(null);
                };
                panel.Children.Add(line);
            }
            var frame = new Border { Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(8), Child = panel, ClipToBounds = true };
            // Below 124 DIPs scale the compact row as one unit, preserving its action target.
            frame.Width = Width;
            return new Viewbox { Width = Width, Child = frame, StretchDirection = StretchDirection.DownOnly };
        }

        private static TextBlock Text(string text, double size, Brush color, double height = double.NaN) => new()
        {
            Text = text, FontFamily = Skin.Face, FontSize = size, FontWeight = FontWeights.SemiBold,
            Foreground = color, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Height = height
        };

        private static FrameworkElement Arrow(string glyph, string action, Action click)
        {
            var arrow = Text(glyph, 20, Skin.Muted);
            var target = new Border { Width = 22, Background = Brushes.Transparent, Child = arrow, Cursor = Cursors.Hand };
            AutomationProperties.SetName(target, action);
            target.MouseEnter += (_, _) => arrow.Foreground = Brushes.White;
            target.MouseLeave += (_, _) => arrow.Foreground = Skin.Muted;
            target.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
            return target;
        }

        private static FrameworkElement BuildFormation(Result result, CardStore store, ArtLoader art)
        {
            var formation = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (Minion minion in result.Board.OrderBy(x => x.Position).Take(7))
            {
                Card card = ResolveCard(store, minion.CardId) ?? art.ArtOnlyCard(minion.CardId);
                bool golden = minion.Golden || minion.CardId.EndsWith("_G", StringComparison.OrdinalIgnoreCase);
                var tile = new BoardTile(card, art, 82, minion.Attack, minion.Health,
                    minion.Keywords, golden);
                if (card != null)
                {
                    void OnFetched(int id)
                    {
                        if (id == card.Id) tile.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (tile.IsLoaded) tile.RetryMissingArt();
                        }));
                    }
                    tile.Loaded += (_, _) => { art.Fetched += OnFetched; tile.Load(); };
                    tile.Unloaded += (_, _) => art.Fetched -= OnFetched;
                }
                formation.Children.Add(tile);
            }
            return formation;
        }

        // A single background reader owns the cache. Only plain summaries cross
        // to WPF; no file handles, JSON documents or visual trees stay cached.
        internal Snapshot Read(string directory) => ReadCached(directory, 5);
        internal static List<Result> History(string directory) => ReadCached(directory, int.MaxValue).Recent;
        private static Snapshot ReadCached(string directory, int limit)
        {
            lock (_files) return ReadCore(directory,limit);
        }
        private static Snapshot ReadCore(string directory, int limit)
        {
            var files = new DirectoryInfo(directory);
            bool persist=string.Equals(files.FullName,RecordPaths.Games,StringComparison.OrdinalIgnoreCase);
            if (persist && !_loaded) RestoreCache();
            bool changed=false;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var all = new List<(Result Result, string Key)>();
            foreach (var file in files.Exists ? files.EnumerateFiles("*.json") : Array.Empty<FileInfo>())
            {
                string path = file.FullName;
                seen.Add(path);
                try
                {
                    long written = file.LastWriteTimeUtc.Ticks, length = file.Length;
                    long index = File.GetLastWriteTimeUtc(StatsWindow.IndexFile(path)).Ticks;
                    if (!_files.TryGetValue(path, out var cached) || cached.Written != written || cached.Length != length || cached.Index != index)
                    {
                        _files[path] = (written, length, index, ReadResult(file));
                        changed=true;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
                {
                    // A concurrent replacement or truncated record can be retried on the next read.
                }
                if (_files.TryGetValue(path, out var item) && item.Row != null)
                    all.Add((item.Row, $"{path}:{item.Written}:{item.Length}"));
            }
            foreach (string removed in _files.Keys.Where(k => !seen.Contains(k)).ToArray())
                changed |= _files.Remove(removed);
            if (persist && changed) PersistCache();
            var unique = all.GroupBy(x => (x.Result.StartedAt,x.Result.Hero,x.Result.Duos))
                .Select(g=>g.OrderByDescending(x=>x.Result.Part.Final).ThenByDescending(x=>x.Result.Rating.After.HasValue).First());
            var ordered = HistoryPart.Completed(unique, x => x.Result.Part).Select(parts =>
            {
                if (parts.Count == 1) return parts[0];
                var final = parts[^1].Result;
                var lineup = parts.Select(x => x.Result).Where(r => r.Turn == final.Turn)
                    .LastOrDefault(r => !r.UnknownOwner && r.Board.Count > 0) ?? final;
                var result = new Result { StartedAt = parts[0].Result.StartedAt, Hero = final.Hero,
                    Place = final.Place, Duos = final.Duos, Turn = final.Turn, Board = lineup.Board,
                    UnknownOwner = lineup.UnknownOwner, Files = parts.SelectMany(p => p.Result.Files).ToArray(),
                    Actions = parts.Sum(p => p.Result.Actions),
                    Rating = parts.LastOrDefault(p => p.Result.Rating.After.HasValue).Result?.Rating ?? final.Rating };
                return (Result: result, Key: string.Join("+", parts.Select(p => p.Key)));
            }).ToList();
            int? solo = ordered.FirstOrDefault(x => !x.Result.Duos).Result?.Rating.After;
            int? duos = ordered.FirstOrDefault(x => x.Result.Duos).Result?.Rating.After;
            var recent = ordered.Take(limit).ToList();
            string key = string.Join("|", recent.Select(x => x.Key)) + $"#{solo}/{duos}";
            return new Snapshot(recent.Select(x => x.Result).ToList(), solo, duos, key);
        }

        private static Result ReadResult(FileInfo file)
        {
            using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var doc = JsonDocument.Parse(stream);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            bool complete = !root.TryGetProperty("final", out var final) || final.ValueKind == JsonValueKind.True;
            int place = Int(root, "place");
            if (complete && place is < 1 or > 8) return null;
            DateTime when = DateTime.TryParse(Str(root, "startedAt"), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeLocal, out DateTime parsed) ? parsed : file.LastWriteTimeUtc;
            int lastTurn = Int(root, "lastTurn");
            var result = new Result { Hero = Str(root, "hero"), StartedAt = Str(root, "startedAt"), Place = place, Turn = lastTurn,
                Duos = Bool(root, "duos"), Files = new[] { file.FullName },
                Rating = HistoryRating.From(NullableInt(root, "ratingBefore"), NullableInt(root, "ratingAfter"),
                    NullableInt(root, "ratingChange")) };
            ReadFinalBoard(root, result);
            if (complete && (string.IsNullOrWhiteSpace(result.Hero) || result.Hero == "?" ||
                (result.Hero=="TB_BaconShop_HERO_Barber" && place==2 && Int(root,"tier")==3 &&
                 StatsWindow.IsProbeFile(file.FullName)))) return null;
            int seat = Int(root, "localPlayerId");
            if (!Bool(root, "seatAware")) StatsWindow.ApplyIndexedFormation(file, result, seat);
            int first = TryProperty(root, "turns", out var turns) && turns.ValueKind == JsonValueKind.Array && turns.GetArrayLength() > 0
                ? Int(turns[0], "Turn") : 0;
            var opponents = new List<(int, string)>();
            if (TryProperty(root, "opponents", out var rounds) && rounds.ValueKind == JsonValueKind.Array)
                foreach (var round in rounds.EnumerateArray())
                    if (TryProperty(round, "players", out var players) && players.ValueKind == JsonValueKind.Array)
                        foreach (var player in players.EnumerateArray())
                            opponents.Add((Int(player, "PlayerId"), Str(player, "Hero")));
            result.Part = result.RestoredPart ?? new HistoryPart(when, result.Hero, result.Duos, seat, first, result.Turn,
                complete, result.Rating, HistoryPart.Roster(opponents));
            return result;
        }

        private static void ReadFinalBoard(JsonElement root, Result result)
        {
            if (!TryProperty(root, "turns", out var turns) || turns.ValueKind != JsonValueKind.Array) return;
            int localId = Int(root, "localPlayerId");
            bool unverified = result.Duos && !Bool(root, "seatAware");
            JsonElement best = default;
            int bestTurn = -1, bestSize = 0;
            foreach (JsonElement turn in turns.EnumerateArray())
            {
                int turnNumber = Int(turn, "Turn");
                int Count(string name) => TryProperty(turn,name,out var a) && a.ValueKind==JsonValueKind.Array ? a.GetArrayLength() : 0;
                result.Actions += TryProperty(turn,"Steps",out var steps) && steps.ValueKind==JsonValueKind.Array
                    ? steps.GetArrayLength() : Count("Played")+Count("Sold")+Count("Cast");
                result.Turn = Math.Max(result.Turn, turnNumber);
                if (turnNumber < bestTurn) continue;
                if (TryProperty(turn, "RecruitBoard", out var own) && own.ValueKind == JsonValueKind.Array)
                {
                    best = own;
                    bestTurn = turnNumber;
                    bestSize = own.GetArrayLength();
                    continue;
                }
                if (localId > 0 && TryProperty(turn, "Opening", out var opening) && opening.ValueKind == JsonValueKind.Array)
                {
                    var local = opening.EnumerateArray().FirstOrDefault(p => Bool(p, "Local") && !Bool(p, "Teammate") && Int(p, "PlayerId") == localId);
                    if (local.ValueKind == JsonValueKind.Object && TryProperty(local, "Board", out var initial) && initial.ValueKind == JsonValueKind.Array)
                    {
                        best = initial;
                        bestTurn = turnNumber;
                        bestSize = initial.GetArrayLength();
                        continue;
                    }
                }
                if (unverified) { result.UnknownOwner = true; continue; }
                if (!TryProperty(turn, "Combat", out var combats) || combats.ValueKind != JsonValueKind.Array) continue;
                foreach (JsonElement frame in combats.EnumerateArray())
                {
                    if (!TryProperty(frame, "Players", out var players) || players.ValueKind != JsonValueKind.Array) continue;
                    foreach (JsonElement player in players.EnumerateArray())
                    {
                        if (!Bool(player, "Local") || Bool(player, "Teammate") ||
                            (localId > 0 && Int(player, "PlayerId") != localId) ||
                            !TryProperty(player, "Board", out var board) || board.ValueKind != JsonValueKind.Array) continue;
                        int size = board.GetArrayLength();
                        if (size == 0 || (turnNumber == bestTurn && size <= bestSize)) continue;
                        bestTurn = turnNumber;
                        bestSize = size;
                        best = board;
                    }
                }
            }
            // Decode only the fullest formation from the last observed combat.
            if (bestSize == 0 || (result.Duos && bestTurn != result.Turn)) return;
            result.UnknownOwner = false;
            foreach (JsonElement item in best.EnumerateArray())
                result.Board.Add(new Minion { CardId = Str(item, "CardId"), Attack = Int(item, "Attack"),
                    Health = Int(item, "Health"), Position = Int(item, "Position"), Golden = Bool(item, "Golden"),
                    Keywords = Strings(item, "Keywords") });
        }

        private static Card ResolveCard(CardStore store, string id)
        {
            Card card = store?.ByExternalId(id);
            if (card != null || string.IsNullOrWhiteSpace(id)) return card;
            string baseId = id.EndsWith("_G", StringComparison.OrdinalIgnoreCase) ? id[..^2] : id;
            card = store?.ByExternalId(baseId);
            if (card != null) return card;
            string unmodified = System.Text.RegularExpressions.Regex.Replace(baseId, @"[te]\d+$", "");
            return unmodified != baseId ? store?.ByExternalId(unmodified) : null;
        }

        private static bool TryProperty(JsonElement e, string name, out JsonElement value)
        {
            if (e.TryGetProperty(name, out value)) return true;
            return e.TryGetProperty(char.ToLowerInvariant(name[0]) + name.Substring(1), out value);
        }
        private static bool Bool(JsonElement e, string name) => TryProperty(e, name, out var v) && v.ValueKind == JsonValueKind.True;
        private static List<string> Strings(JsonElement e, string name) => TryProperty(e, name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()).ToList() : new List<string>();
        private static string Str(JsonElement e, string name) => TryProperty(e, name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";
        private static int Int(JsonElement e, string name) => TryProperty(e, name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : 0;
        private static int? NullableInt(JsonElement e, string name) => TryProperty(e, name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : (int?)null;
    }
}
