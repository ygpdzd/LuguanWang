using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LuguanWang.Ui.Codex
{
    internal sealed partial class StatsWindow
    {
        private static readonly Dictionary<string, Brush> TrackColors = new()
        {
            ["bought"] = Skin.Gain, ["sold"] = Skin.B(Color.FromRgb(255, 156, 112)),
            ["played"] = Skin.B(Color.FromRgb(108, 190, 255)), ["cast"] = Skin.B(Color.FromRgb(204, 151, 255)),
            ["autoCast"] = Skin.B(Color.FromRgb(241, 161, 220)), ["shopBuff"] = Skin.B(Color.FromRgb(128, 222, 181)),
            ["triple"] = Skin.B(Color.FromRgb(255, 211, 83)), ["gild"] = Skin.B(Color.FromRgb(255, 162, 50)),
            ["attack"] = Skin.B(Color.FromRgb(255, 162, 80)), ["summon"] = Skin.Gain, ["death"] = Skin.Loss,
            ["left"] = Skin.B(Color.FromRgb(193, 175, 159)), ["target"] = Skin.B(Color.FromRgb(137, 165, 255)),
            ["trigger"] = Skin.Accent, ["stats"] = Skin.B(Color.FromRgb(83, 213, 215)),
            ["damage"] = Skin.B(Color.FromRgb(255, 127, 187)), ["keyword"] = Skin.B(Color.FromRgb(189, 217, 116)),
            ["system"] = Skin.Muted, ["other"] = Skin.Text
        };

        private sealed record TimeNode(int Time, List<StepDoc> Steps)
        {
            public readonly List<(int Start, int Count)> Runs = StatsWindow.Runs(Steps);
        }
        private sealed record Track(string Id, string Title, int Count, (int Time, int Count, bool Lit)[] Marks);

        // One domain per phase, computed before filtering. Poll batches can contain
        // thousands of actions with the exact same clock value. Keep their log order.
        private sealed class PhaseTimeline
        {
            public readonly List<Track> Tracks = new();
            public readonly List<TimeNode> Nodes = new();
            public readonly List<StepDoc> Untimed = new();
            public readonly int[] Samples;
            public readonly int Start, Duration, LastAction;
            public bool FocusActions { get; set; }
            public int Range => FocusActions ? LastAction : Duration;
            public readonly string Filter;
            public int Position { get; set; }

            public PhaseTimeline(TurnDoc doc, string phase, List<StepDoc> raw, List<StepDoc> events, string filter)
            {
                Filter = filter;
                var samples = phase switch
                {
                    "recruit" => doc?.Snapshots?.Select(s => s.At),
                    "combat" => doc?.Combat?.Select(s => s.At),
                    _ => null
                } ?? Enumerable.Empty<string>();
                const int day = 86400000;
                static int Read(string at) => TimeOnly.TryParseExact(at, new[] { "HH:mm:ss", "HH:mm:ss.FFFFFFF" },
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? (int)(time.Ticks / TimeSpan.TicksPerMillisecond) : -1;
                var times = raw.Select(s => s.At).Concat(samples).Where(t => t != null).Distinct().ToDictionary(t => t, Read);
                var valid = times.Values.Where(t => t >= 0).ToArray();
                if (valid.Length > 0 && valid.Max() - valid.Min() > day / 2)
                    foreach (string key in times.Keys.ToList())
                        if (times[key] is >= 0 and < day / 2) times[key] += day;
                Start = times.Values.Where(t => t >= 0).DefaultIfEmpty(-1).Min();
                Duration = times.Values.DefaultIfEmpty(-1).Max() - Start;
                int Offset(string at) => at != null && times[at] >= 0 ? times[at] - Start : -1;
                LastAction = raw.Select(s => Offset(s.At)).DefaultIfEmpty(-1).Max();
                Samples = samples.Select(Offset).ToArray();
                // Keep individual track markers but present the full chain only once,
                // anchored at the first event matching the user's current filter.
                foreach (var batch in events.DistinctBy(s => s.Root ?? s).GroupBy(s => Offset(s.At)).OrderBy(b => b.Key))
                    if (batch.Key < 0) Untimed.AddRange(batch);
                    else Nodes.Add(new(batch.Key, batch.Select(s => s.Root ?? s).ToList()));

                var selected = events.ToHashSet();
                var categories = raw.ToLookup(EventKind);
                foreach (var (id, title) in EventFilters)
                {
                    var entries = (id == "gild" ? raw.Where(IsGild) : categories[id]).ToList();
                    if (entries.Count == 0) continue;
                    var marks = entries.GroupBy(s => Offset(s.At)).Where(g => g.Key >= 0).OrderBy(g => g.Key)
                        .Select(g => (g.Key, g.Count(), g.Any(selected.Contains) && (filter == id || !TrackColors.ContainsKey(filter)))).ToArray();
                    Tracks.Add(new(id, title, entries.Count, marks));
                }
            }

            public int SampleAt(int at) => Array.FindLastIndex(Samples, t => t >= 0 && t <= at) + 1;
            public static string Elapsed(int ms) => TimeSpan.FromMilliseconds(ms).ToString(@"mm\:ss");
            public string WallTime(int at) => TimeSpan.FromMilliseconds(Start + at).ToString(@"hh\:mm\:ss\.fff");
        }

        // Draw one lightweight surface rather than one WPF element per log entry.
        private sealed class TimePlot : FrameworkElement
        {
            public const int Row = 19, Ruler = 22;
            private const double Edge = 17;
            private readonly PhaseTimeline _clock;
            private readonly Action<int> _preview;
            private readonly Action<int, string> _seek;
            private Point _down;
            private bool _drag;
            private double Span => Math.Max(1, ActualWidth - Edge * 2);
            private double X(int ms) => Edge + Span * ms / Math.Max(1, _clock.Range);

            public TimePlot(PhaseTimeline clock, Action<int> preview, Action<int, string> seek)
            {
                _clock = clock;
                _preview = preview;
                _seek = seek;
                Height = Ruler + Row * clock.Tracks.Count + (clock.Samples.Length > 0 ? Row : 10);
                Cursor = Cursors.Hand;
                Focusable = true;
                ClipToBounds = true;
            }

            protected override void OnRender(DrawingContext dc)
            {
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
                int duration = _clock.Range;
                double bottom = ActualHeight - (_clock.Samples.Length > 0 ? Row / 2d : 4);
                var guide = new Pen(Skin.LineSoft, 1);
                int interval = new[] { 100, 250, 500, 1000, 2000, 5000, 10000, 15000, 30000, 60000, 120000, 300000 }
                    .FirstOrDefault(t => t * Span >= duration * 55d, Math.Max(1, duration));
                void Tick(int ms)
                {
                    double x = X(ms);
                    var text = new FormattedText(duration < 5000 ? (ms / 1000d).ToString("0.##") + "s" : PhaseTimeline.Elapsed(ms),
                        CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Skin.Face, FontStyles.Normal,
                        FontWeights.Normal, FontStretches.Normal), 10, Skin.Muted, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    dc.DrawText(text, new Point(Math.Clamp(x - text.Width / 2, 0, Math.Max(0, ActualWidth - text.Width)), 1));
                    dc.DrawLine(guide, new(x, Ruler - 4), new(x, bottom));
                }
                if (_clock.Start < 0) return;
                Tick(0);
                for (int t = interval; t < duration && X(duration) - X(t) > 42; t += interval) Tick(t);
                if (duration > 0 && Span > 42) Tick(duration);
                for (int i = 0; i < _clock.Tracks.Count; i++)
                {
                    var track = _clock.Tracks[i];
                    double y = Ruler + (i + .5) * Row;
                    dc.DrawLine(guide, new(Edge, y), new(Edge + Span, y));
                    foreach (var mark in track.Marks)
                    {
                        double h = Math.Min(15, 8 + 2 * Math.Log2(mark.Count));
                        if (!mark.Lit) dc.PushOpacity(.28);
                        dc.DrawRoundedRectangle(TrackColors[track.Id], null, new Rect(X(mark.Time) - 2, y - h / 2, 4, h), 2, 2);
                        if (!mark.Lit) dc.Pop();
                    }
                }
                dc.DrawLine(new Pen(Skin.Line, 1), new(Edge, bottom), new(Edge + Span, bottom));
                foreach (int ms in _clock.Samples)
                    if (ms >= 0 && ms <= duration) dc.DrawEllipse(Skin.Muted, null, new(X(ms), bottom), 1.6, 1.6);
                double cursor = X(_clock.Position);
                dc.DrawLine(new Pen(Skin.Text, 1.2), new(cursor, Ruler - 4), new(cursor, bottom));
                dc.DrawEllipse(Skin.Text, null, new(cursor, Ruler - 4), 3, 3);
                dc.DrawEllipse(Skin.Text, null, new(cursor, bottom), 3, 3);
            }

            private int At(double x) => (int)Math.Round(Math.Clamp((x - Edge) / Span, 0, 1) * _clock.Range);
            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
            {
                Focus();
                _down = e.GetPosition(this);
                _drag = false;
                CaptureMouse();
                e.Handled = true;
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (!IsMouseCaptured) return;
                double x = e.GetPosition(this).X;
                _drag |= Math.Abs(x - _down.X) > 3;
                if (_drag) _preview(At(x));
            }
            protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
            {
                if (!IsMouseCaptured) return;
                var point = e.GetPosition(this);
                ReleaseMouseCapture();
                e.Handled = true;
                SeekPoint(point, _drag);
            }
            private void SeekPoint(Point point, bool drag)
            {
                int lane = (int)Math.Floor((point.Y - Ruler) / Row);
                if (!drag && lane >= 0 && lane < _clock.Tracks.Count)
                {
                    var track = _clock.Tracks[lane];
                    if (track.Marks.Length > 0)
                    {
                        var mark = track.Marks.MinBy(m => Math.Abs(X(m.Time) - point.X));
                        if (Math.Abs(X(mark.Time) - point.X) <= 6)
                        {
                            _seek(mark.Time, track.Id);
                            return;
                        }
                    }
                }
                if (!drag && lane == _clock.Tracks.Count && _clock.Samples.Length > 0)
                {
                    int sample = _clock.Samples.Where(t => t >= 0 && t <= _clock.Range).DefaultIfEmpty(-1).MinBy(t => Math.Abs(X(t) - point.X));
                    if (sample >= 0 && Math.Abs(X(sample) - point.X) <= 6) { _seek(sample, null); return; }
                }
                _seek(At(point.X), null);
            }
            protected override void OnKeyDown(KeyEventArgs e)
            {
                var nodes = _clock.Nodes;
                int at = _clock.Position;
                switch (e.Key)
                {
                    case Key.Left: at = nodes.LastOrDefault(n => n.Time < at)?.Time ?? 0; break;
                    case Key.Right: at = nodes.FirstOrDefault(n => n.Time > at)?.Time ?? _clock.Range; break;
                    case Key.Home: at = 0; break;
                    case Key.End: at = _clock.Range; break;
                    default: return;
                }
                e.Handled = true;
                _seek(at, null);
            }
        }

        private FrameworkElement TimelineView(PhaseTimeline clock, int? position, StackPanel stream, int localId,
            Action<string, int> filter, Action<int> state)
        {
            TimePlot plot = null;
            Border shell = null;
            bool repeatsOnly = false;
            int lastSample = -1;
            var panel = new StackPanel();
            var header = new DockPanel { Margin = new Thickness(2, 0, 2, 5) };
            var readout = Skin.Label("", 12, Skin.Accent);
            if (clock.LastAction > 0 && clock.LastAction < clock.Duration * .75)
            {
                var zoom = Skin.Label("", 11, Skin.Accent);
                void Caption() => zoom.Text = clock.FocusActions ? "查看全程" : "聚焦操作";
                Caption();
                var button = new Border { Child = zoom, Cursor = Cursors.Hand, Margin = new Thickness(12, 0, 0, 0),
                    Background = Skin.SurfaceRaised, CornerRadius = new CornerRadius(4), Padding = new Thickness(7, 2, 7, 2) };
                button.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    clock.FocusActions = !clock.FocusActions;
                    Caption();
                    Seek(Math.Min(clock.Position, clock.Range), null);
                };
                DockPanel.SetDock(button, Dock.Right);
                header.Children.Add(button);
            }
            var hint = Skin.Label("点类别筛选 · 拖动定位", 11, Skin.Muted);
            DockPanel.SetDock(hint, Dock.Right);
            header.Children.Add(hint);
            header.Children.Add(readout);
            panel.Children.Add(header);
            var chart = new DockPanel();
            var labels = new StackPanel { Width = 97, Margin = new Thickness(0, TimePlot.Ruler, 0, 0) };
            DockPanel.SetDock(labels, Dock.Left);
            chart.Children.Add(labels);
            foreach (var track in clock.Tracks)
            {
                bool active = clock.Filter == track.Id;
                var label = Skin.Label($"{track.Title}  {track.Count}", 11, TrackColors[track.Id]);
                label.Margin = new Thickness(6, 0, 0, 0);
                label.VerticalAlignment = VerticalAlignment.Center;
                var button = new Border { Height = TimePlot.Row, Child = label, CornerRadius = new CornerRadius(4),
                    Cursor = Cursors.Hand, Background = active ? Skin.SurfaceRaised : Brushes.Transparent };
                button.MouseLeftButtonUp += (_, e) => { e.Handled = true; filter(active ? "all" : track.Id, clock.Position); };
                labels.Children.Add(button);
            }
            if (clock.Samples.Length > 0)
                labels.Children.Add(new Border { Height = TimePlot.Row, Padding = new Thickness(6, 0, 0, 0),
                    Child = Skin.Label($"状态快照  {clock.Samples.Length}", 10, Skin.Muted) });
            panel.Children.Add(chart);
            shell = new Border { Background = Skin.Surface, CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 7, 8, 4), Child = panel };
            plot = new TimePlot(clock, Preview, Seek);
            chart.Children.Add(plot);
            void Preview(int at)
            {
                clock.Position = at;
                readout.Text = $"{PhaseTimeline.Elapsed(at)} / {PhaseTimeline.Elapsed(clock.Duration)}     {clock.WallTime(at)}";
                plot.InvalidateVisual();
            }
            void Seek(int at, string kind)
            {
                if (kind != null && kind != clock.Filter)
                {
                    filter(kind, at);
                    return;
                }
                Preview(at);
                int sample = clock.SampleAt(at);
                if (lastSample != sample) state(lastSample = sample);
                stream.Children.Clear();
                var nodes = clock.Nodes;
                if (nodes.Count > 0)
                {
                    int repeats = nodes.Sum(n => n.Runs.Count(r => r.Count > 1));
                    var title = new DockPanel { Margin = new Thickness(0, 4, 0, 6) };
                    if (repeats > 0)
                    {
                        var button = Chip($"连续触发  {repeats} 组", repeatsOnly, () => { repeatsOnly = !repeatsOnly; Seek(at, null); });
                        DockPanel.SetDock(button, Dock.Right);
                        title.Children.Add(button);
                    }
                    if (repeatsOnly) nodes = nodes.Where(n => n.Runs.Any(r => r.Count > 1)).ToList();
                    int index = nodes.FindLastIndex(n => n.Time <= at);
                    int matches = index < 0 ? 0 : repeatsOnly ? nodes[index].Runs.Where(r => r.Count > 1).Sum(r => r.Count) : nodes[index].Steps.Count;
                    string focus = index < 0 ? "尚无操作" : nodes[index].Time == at ? $"此刻  {matches} 条" :
                        $"上一条距此  {(at - nodes[index].Time) / 1000d:0.###} 秒";
                    title.Children.Add(Skin.Label($"时间轴   ·   {focus}", 12, Skin.Muted));
                    stream.Children.Add(title);
                    ShowTimeNodes(stream, clock, nodes, index, localId, repeatsOnly, time =>
                    {
                        Seek(time, null);
                        shell.BringIntoView();
                    });
                }
                if (clock.Untimed.Count > 0)
                {
                    FrameworkElement Missing() => EventList(clock.Untimed, Runs(clock.Untimed), localId);
                    stream.Children.Add(nodes.Count == 0 ? Missing() : Fold($"未记录时间  ·  {clock.Untimed.Count} 条", Missing));
                }
            }
            Seek(position ?? clock.Nodes.FirstOrDefault()?.Time ?? clock.Duration, null);
            if (clock.Start < 0)
            {
                readout.Text = clock.Tracks.Count == 0 ? "本阶段未记录操作" : "无时间戳 · 按记录顺序展示";
                hint.Visibility = Visibility.Collapsed;
                chart.Children.Clear();
                var list = new WrapPanel();
                while (labels.Children.Count > 0)
                {
                    var item = labels.Children[0];
                    labels.Children.RemoveAt(0);
                    list.Children.Add(item);
                }
                chart.Children.Add(list);
            }
            return shell;
        }

        // Materialize a short stretch of the rail. Additional nodes append in place;
        // a dense batch expands lazily instead of creating thousands of card controls.
        private void ShowTimeNodes(StackPanel stream, PhaseTimeline clock, List<TimeNode> nodes, int selected,
            int localId, bool repeatsOnly, Action<int> seek)
        {
            const int batch = 10;
            int start = Math.Max(0, selected), end = start;
            var rail = new StackPanel();
            Border earlier = null, later = null;
            earlier = Chip("↑ 展开更早记录", false, Earlier);
            later = Chip("↓ 展开后续记录", false, Later);
            earlier.HorizontalAlignment = later.HorizontalAlignment = HorizontalAlignment.Left;
            earlier.Visibility = start > 0 ? Visibility.Visible : Visibility.Collapsed;
            stream.Children.Add(earlier);
            stream.Children.Add(rail);
            stream.Children.Add(later);
            Later();
            void Earlier()
            {
                int limit = Math.Max(0, start - batch);
                while (start > limit) rail.Children.Insert(0, Node(--start));
                if (start == 0) earlier.Visibility = Visibility.Collapsed;
            }
            void Later()
            {
                int limit = Math.Min(nodes.Count, end + batch);
                while (end < limit) rail.Children.Add(Node(end++));
                if (end == nodes.Count) later.Visibility = Visibility.Collapsed;
            }
            FrameworkElement Node(int i)
            {
                var node = nodes[i];
                var steps = node.Steps;
                var runs = repeatsOnly ? node.Runs.Where(r => r.Count > 1).ToList() : node.Runs;
                var row = new DockPanel();
                bool current = i == selected;
                var label = new StackPanel { Margin = new Thickness(0, 8, 0, 6) };
                label.Children.Add(Skin.Label(PhaseTimeline.Elapsed(node.Time), 12, current ? Skin.Accent : Skin.Text));
                label.Children.Add(Skin.Label(clock.WallTime(node.Time), 10, Skin.Muted));
                var time = new Border { Width = 81, Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = label };
                time.MouseLeftButtonUp += (_, e) => { e.Handled = true; seek(node.Time); };
                DockPanel.SetDock(time, Dock.Left);
                row.Children.Add(time);
                var line = new Grid { Width = 19 };
                line.Children.Add(new Border { Width = 1, Background = Skin.Line, Margin = new Thickness(0, i == 0 ? 16 : 0, 0, 0),
                    Height = i == nodes.Count - 1 ? (i == 0 ? 0 : 16) : double.NaN,
                    VerticalAlignment = i == nodes.Count - 1 ? VerticalAlignment.Top : VerticalAlignment.Stretch });
                line.Children.Add(new Border { Width = 10, Height = 10, Margin = new Thickness(0, 11, 0, 0),
                    Background = TrackColors[EventKind(steps[runs[0].Start])], BorderBrush = current ? Skin.Text : Skin.Canvas,
                    BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Top });
                DockPanel.SetDock(line, Dock.Left);
                row.Children.Add(line);
                var items = new StackPanel { Margin = new Thickness(5, 2, 0, 4) };
                if (runs.Count <= 3) items.Children.Add(EventList(steps, runs, localId, true));
                else
                {
                    items.Children.Add(EventList(steps, runs.GetRange(0, 1), localId, true));
                    var rest = runs.GetRange(1, runs.Count - 1);
                    items.Children.Add(Fold($"同一时间  ·  另有 {rest.Sum(r => r.Count)} 条", () => EventList(steps, rest, localId, true)));
                }
                row.Children.Add(items);
                return row;
            }
        }
    }
}
