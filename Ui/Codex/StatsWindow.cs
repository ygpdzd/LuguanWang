using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using LuguanWang.Cloud;
using LuguanWang.Data;
using LuguanWang.Game;

namespace LuguanWang.Ui.Codex
{
    /// <summary>
    /// 我的战绩：名次分布、英雄统计、最近对局，每局可点开按回合回放打牌卖牌的先后。
    /// 数据两个来源：本地 games/*.json（一直都在，断网也能看）；云端（绑了账号才能切，
    /// 拉的是自己名下的对局，跨机器）。统计只算终局记录。
    /// </summary>
    internal sealed class StatsWindow : Window
    {
        public static void ShowFor(CodexPanel panel)
        {
            SettingsWindow.ShowFor(panel, "history");
        }

        public static UIElement CreateEmbedded(CodexPanel panel)
        {
            var view = new StatsWindow(panel);
            var content = view.Content as UIElement;
            view.Content = null;
            return content;
        }

        internal static void CheckGoldenNameForTest(CodexPanel panel)
        {
            var view = new StatsWindow(panel);
            if (view.NameOf("BG20_101_G") != "金色-路霸野猪人")
                throw new InvalidOperationException("金色卡牌未显示金色前缀和基础卡的中文名称");
            view.Content = null;
        }

        private readonly CodexPanel _panel;
        private readonly StackPanel _body = new StackPanel();
        private readonly TextBlock _status = new TextBlock
        {
            FontSize = 11,
            Foreground = Skin.Muted,
            Margin = new Thickness(0, 8, 0, 0),
            TextWrapping = TextWrapping.Wrap
        };
        private Border _localChip, _cloudChip;
        private int _source;                                  // 0 = 本地，1 = 云端
        private List<GameDoc> _games = new List<GameDoc>();
        private List<GameDoc> _beforeShared;
        private string _sharedAlias;

        private StatsWindow(CodexPanel panel)
        {
            _panel = panel;
            Title = "炉管王 · 我的战绩";
            ShowInTaskbar = false;
            Width = 620;
            Height = 720;
            MinWidth = 480;
            MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Skin.Canvas;
            TextElement.SetFontFamily(this, Skin.Face);
            TextElement.SetForeground(this, Skin.Text);

            var root = new Grid { Margin = new Thickness(22, 20, 22, 18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var heading = new StackPanel();
            heading.Children.Add(new TextBlock { Text = "我的战绩", FontSize = 21,
                FontWeight = FontWeights.SemiBold, Foreground = Skin.Text });
            heading.Children.Add(new TextBlock { Text = "对局记录和名次统计", FontSize = 11,
                Foreground = Skin.Muted, Margin = new Thickness(0, 3, 0, 0) });
            Grid.SetRow(heading, 0);
            root.Children.Add(heading);

            var chips = new StackPanel { Orientation = Orientation.Horizontal };
            _localChip = Chip("本地记录", _source == 0, () => PickSource(0));
            _cloudChip = Chip("云端", _source == 1, () => PickSource(1));
            _cloudChip.Margin = new Thickness(8, 0, 0, 0);
            if (!CloudSync.SignedIn)
            {
                _cloudChip.Opacity = 0.45;
                _cloudChip.ToolTip = "先在设置 ⚙ 里开启数据共建并绑定账号";
            }
            chips.Children.Add(_localChip);
            chips.Children.Add(_cloudChip);
            chips.Margin = new Thickness(0, 18, 0, 0);
            Grid.SetRow(chips, 1);
            root.Children.Add(chips);

            Grid.SetRow(_status, 2);
            root.Children.Add(_status);

            var scroll = new ScrollViewer
            {
                Content = _body,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Margin = new Thickness(0, 4, 0, 0)
            };
            Grid.SetRow(scroll, 3);
            root.Children.Add(scroll);

            Content = root;
            Load();
        }

        private void PickSource(int source)
        {
            if (source == 1 && !CloudSync.SignedIn) return;
            _source = source;
            _localChip.Relight(_source == 0);
            _cloudChip.Relight(_source == 1);
            Load();
        }

        private void Load()
        {
            if (_source == 0) LoadLocal(); else LoadCloud();
        }

        // ── 数据 ────────────────────────────────────────────────────────────────────────

        private static string GamesDir() => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LuguanWang", "games");

        private void LoadLocal()
        {
            _sharedAlias = null;
            var games = new List<GameDoc>();
            try
            {
                if (Directory.Exists(GamesDir()))
                    foreach (string file in Directory.GetFiles(GamesDir(), "*.json"))
                        try
                        {
                            var g = TryParse(File.ReadAllText(file));
                            if (g != null) games.Add(g);
                        }
                        catch { /* one damaged or changing file must not hide every other match */ }
            }
            catch { /* 读不到就读不到了 */ }
            _games = Deduplicate(SortDesc(games));
            Render();
        }

        private void LoadCloud()
        {
            _sharedAlias = null;
            _body.Children.Clear();
            _status.Text = "云端加载中…";
            CloudSync.FetchMyGames((list, err) => Dispatcher.Invoke(() =>
            {
                if (err != null)
                {
                    _games = new List<GameDoc>();
                    _status.Text = "云端读取失败：" + err;
                    _body.Children.Add(Hint("拉不到云端就先看本地记录——本地一直都在。"));
                    RenderEmpty();
                    return;
                }
                var games = new List<GameDoc>();
                foreach (string raw in list)
                {
                    var g = TryParse(raw);
                    if (g != null) games.Add(g);
                }
                _status.Text = "云端 " + games.Count + " 局";
                _games = Deduplicate(SortDesc(games));
                Render();
            }));
        }

        private static GameDoc TryParse(string raw)
        {
            try
            {
                var g = JsonSerializer.Deserialize<GameDoc>(raw);
                // Only a confirmed Battlegrounds result is a game. Reader misses and aborted
                // sessions used to be shown in 最近对局 as fake games with hero ? / place 0.
                return g != null && g.Final && g.Place >= 1 && g.Place <= 8
                    && !string.IsNullOrWhiteSpace(g.Hero) && g.Hero != "?"
                    && !IsSyntheticProbe(g) ? g : null;
            }
            catch { return null; }
        }

        private static List<GameDoc> SortDesc(List<GameDoc> games) => games
            .OrderByDescending(g => DateTime.TryParse(g.StartedAt, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var t) ? t : DateTime.MinValue)
            .ToList();

        private static List<GameDoc> Deduplicate(List<GameDoc> games) => games
            .GroupBy(GameKey, StringComparer.Ordinal)
            .Select(g => g.OrderByDescending(x => DateTime.TryParse(x.StartedAt, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var t) ? t : DateTime.MinValue).First())
            .OrderByDescending(g => DateTime.TryParse(g.StartedAt, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var t) ? t : DateTime.MinValue)
            .ToList();

        private static string GameKey(GameDoc g) => string.Join("|",
            g.StartedAt ?? "", g.Hero ?? "", g.Duos ? "1" : "0");

        private static bool IsSyntheticProbe(GameDoc g)
        {
            // Older development builds wrote the built-in two-turn Barber probe into the real
            // games folder. Keep it out of the user's history without rejecting a legitimate
            // short match with a different hero or action set.
            if (!string.Equals(g.Hero, "TB_BaconShop_HERO_Barber", StringComparison.Ordinal)
                || g.Place != 2 || g.Tier != 3 || g.Turns == null || g.Turns.Count != 2)
                return false;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var turn in g.Turns)
            {
                foreach (var c in turn.Played ?? new List<CardRef>()) ids.Add(c.CardId ?? "");
                foreach (var c in turn.Sold ?? new List<CardRef>()) ids.Add(c.CardId ?? "");
                foreach (var c in turn.Cast ?? new List<CardRef>()) ids.Add(c.CardId ?? "");
                foreach (var c in turn.Golden ?? new List<CardRef>()) ids.Add(c.CardId ?? "");
            }
            return ids.Count > 0 && ids.All(id => id is "BGS_001" or "BGS_002" or "BGS_003"
                or "BGS_003_G" or "BGS_005" or "BGS_507");
        }

        // ── 渲染 ────────────────────────────────────────────────────────────────────────

        private void Render()
        {
            _body.Children.Clear();
            if (_sharedAlias != null)
            {
                var back = Chip("← 返回我的战绩", false, ReturnFromShared);
                back.HorizontalAlignment = HorizontalAlignment.Left;
                _body.Children.Add(back);
                _body.Children.Add(Hint("公开昵称：" + _sharedAlias + "。昵称未经游戏账号验证，同名记录可能来自不同玩家。"));
            }
            if (_games.Count == 0) { RenderEmpty(); return; }

            var finals = _games.Where(g => g.Place > 0).ToList();
            int games = finals.Count;
            double avgPlace = games > 0 ? finals.Average(g => g.Place) : 0;
            int wins = finals.Count(g => g.Place == 1);
            var knownTurns = finals.Select(LastTurn).Where(turn => turn > 0).ToList();
            string avgTurns = knownTurns.Count > 0
                ? knownTurns.Average().ToString("F1", CultureInfo.InvariantCulture) : "—";
            _status.Text = string.Format(CultureInfo.InvariantCulture,
                _sharedAlias == null ? "已记录的终局对局 · {0} 局" : "公开历史 · {0} 局", games);

            var summary = new Grid { Margin = new Thickness(0, 17, 4, 4) };
            for (int i = 0; i < 4; i++) summary.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            SummaryCard(summary, 0, "总对局", games.ToString(CultureInfo.InvariantCulture));
            SummaryCard(summary, 1, "平均名次", avgPlace.ToString("F2", CultureInfo.InvariantCulture));
            SummaryCard(summary, 2, "第一名", wins.ToString(CultureInfo.InvariantCulture));
            SummaryCard(summary, 3, "平均回合", avgTurns);
            _body.Children.Add(summary);

            _body.Children.Add(Section("名次分布"));
            int maxPlace = Math.Max(1, finals.Count > 0 ? finals.Max(g => g.Place) : 1);
            var counts = new int[maxPlace + 1];
            foreach (var g in finals) counts[g.Place]++;
            int maxCount = Math.Max(1, counts.Max());
            for (int p = 1; p <= maxPlace; p++)
                _body.Children.Add(PlaceBar(p, counts[p], maxCount));

            _body.Children.Add(Section("英雄统计"));
            var heroes = finals.GroupBy(g => g.Hero)
                .Select(gr => new { Hero = gr.Key, Games = gr.Count(), Avg = gr.Average(x => x.Place) })
                .OrderByDescending(h => h.Games).Take(12);
            var heroHead = Head("英雄", "局数", "平均名次");
            _body.Children.Add(heroHead);
            foreach (var h in heroes)
                _body.Children.Add(LineRow(NameOf(h.Hero), h.Games.ToString(), h.Avg.ToString("F2", CultureInfo.InvariantCulture)));

            _body.Children.Add(Section("最近对局（点开看每回合顺序）"));
            foreach (var g in _games.Take(20))
            {
                int actions = g.Turns?.Sum(t => t.Steps?.Count
                    ?? (t.Played?.Count ?? 0) + (t.Sold?.Count ?? 0) + (t.Cast?.Count ?? 0) + (t.Golden?.Count ?? 0)) ?? 0;
                _body.Children.Add(GameRow(g, actions));
            }
        }

        private static void SummaryCard(Grid row, int column, string label, string value)
        {
            var copy = new StackPanel();
            copy.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = Skin.Muted });
            copy.Children.Add(new TextBlock { Text = value, FontSize = 24,
                FontWeight = FontWeights.SemiBold, Foreground = Skin.Text,
                Margin = new Thickness(0, 6, 0, 0) });
            var card = new Border { Background = Skin.Surface, CornerRadius = new CornerRadius(10),
                Padding = new Thickness(13, 12, 10, 12), Margin = new Thickness(0, 0, 8, 0),
                Child = copy };
            Grid.SetColumn(card, column);
            row.Children.Add(card);
        }

        private void RenderEmpty()
        {
            _body.Children.Add(Hint(_sharedAlias != null ? "该昵称暂时没有公开记录。"
                : _source == 0
                ? "还没有终局记录。打完一局后这里就有了。"
                : "云端还没有对局。绑定账号后打一局试试。"));
        }

        private FrameworkElement PlaceBar(int place, int count, int maxCount)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            row.Children.Add(new TextBlock
            {
                Text = "第" + place + "名",
                FontSize = 12,
                Foreground = Skin.Muted,
                Width = 52,
                VerticalAlignment = VerticalAlignment.Center
            });
            row.Children.Add(new Border
            {
                Background = place == 1 ? Skin.Accent : Skin.B(Color.FromRgb(0x68, 0x72, 0x80)),
                CornerRadius = new CornerRadius(3),
                Height = 9,
                Width = count == 0 ? 2 : 36 + 300.0 * count / maxCount,
                VerticalAlignment = VerticalAlignment.Center
            });
            row.Children.Add(new TextBlock
            {
                Text = " " + count,
                FontSize = 12,
                Foreground = Skin.Text,
                VerticalAlignment = VerticalAlignment.Center
            });
            return row;
        }

        private FrameworkElement GameRow(GameDoc g, int actions)
        {
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var place = new Border { Width = 42, Height = 42,
                CornerRadius = new CornerRadius(10),
                Background = g.Place == 1 ? Skin.Alpha(Skin.Gold, 0x35) : Skin.SurfaceRaised,
                Child = new TextBlock { Text = "#" + g.Place, FontSize = 17,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = g.Place == 1 ? Skin.Accent : Skin.Text,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center } };
            line.Children.Add(place);
            var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            copy.Children.Add(new TextBlock { Text = NameOf(g.Hero), FontSize = 13,
                FontWeight = FontWeights.SemiBold, Foreground = Skin.Text,
                TextTrimming = TextTrimming.CharacterEllipsis });
            copy.Children.Add(new TextBlock { Text = (g.Duos ? "双打" : "单打") + " · "
                + LastTurn(g) + " 回合 · " + actions + " 条记录",
                FontSize = 11, Foreground = Skin.Muted, Margin = new Thickness(0, 3, 0, 0) });
            Grid.SetColumn(copy, 1); line.Children.Add(copy);
            var date = new TextBlock { Text = g.StartedAt ?? "", FontSize = 11,
                Foreground = Skin.Muted, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0) };
            Grid.SetColumn(date, 2); line.Children.Add(date);
            var row = new Border
            {
                Background = Skin.Surface,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(13, 10, 13, 10),
                Margin = new Thickness(0, 0, 0, 7),
                Cursor = Cursors.Hand,
                Child = line
            };
            row.MouseLeftButtonUp += (s, e) => { e.Handled = true; ShowDetail(g); };
            row.MouseEnter += (s, e) => row.Background = Skin.SurfaceRaised;
            row.MouseLeave += (s, e) => row.Background = Skin.Surface;
            return row;
        }

        /// <summary>One game, turn by turn, in the order things happened.</summary>
        private void ShowDetail(GameDoc g)
        {
            _body.Children.Clear();
            var replayTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(650)
            };
            var back = Chip("← 返回", false, () => { replayTimer.Stop(); Render(); });
            back.HorizontalAlignment = HorizontalAlignment.Left;
            _body.Children.Add(back);

            string label = NameOf(g.Hero) + (g.Duos ? "（双打）" : "") + " · 第" + g.Place + "名"
                + " · " + g.StartedAt;
            _body.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = Skin.B(Skin.GoldHot),
                Margin = new Thickness(0, 10, 0, 4)
            });

            var allSteps = g.Turns?.SelectMany(t => t.Steps ?? new List<StepDoc>()).ToList()
                ?? new List<StepDoc>();
            var overview = new WrapPanel { Margin = new Thickness(0, 5, 0, 5) };
            foreach (var (caption, value) in new[] {
                ("最晚回合", LastTurn(g)),
                ("打出", allSteps.Count(s => s.Action == "played")),
                ("施放", allSteps.Count(s => s.Action == "cast")),
                ("我方触发", allSteps.Count(s => s.Action == "trigger"
                    && (g.LocalPlayerId <= 0 || s.PlayerId == g.LocalPlayerId))),
                ("指向/攻击", allSteps.Count(s => s.TargetEntityId > 0 && s.Action != "change")),
                ("属性变化", allSteps.Count(s => s.Action == "change")),
                ("召唤/离场", allSteps.Count(s => s.Action == "summon" || s.Action == "death")) })
            {
                overview.Children.Add(new Border {
                    Background = Skin.SurfaceRaised, CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 7, 7),
                    Child = new TextBlock { Text = caption + "  " + value,
                        FontSize = 11, Foreground = Skin.Text }
                });
            }
            _body.Children.Add(overview);
            var recording = !string.IsNullOrWhiteSpace(g.ReplayId)
                ? new ReplayWatcher.Recording { Id = g.ReplayId }
                : ReplayWatcher.Find(g.StartedAt, g.Hero, g.Place);
            _body.Children.Add(Section("炉石原版动作回放"));
            if (recording == null)
                _body.Children.Add(Hint("没有找到唯一匹配的 HS Replay Watcher 原始录制。本局仍可查看下方记录到的事件，但无法按原版动作过程重放。请确认 Watcher 录制已开启，并且本局的本地录制文件仍保留。"));
            else
            {
                _body.Children.Add(Hint("已匹配本机原始录制 " + recording.Id + "。回放由炉石客户端渲染，不会上传录制文件。"));
                var launch = Chip("在控制中心内回放", false, () =>
                {
                    replayTimer.Stop();
                    _body.Children.Clear();
                    _body.Children.Add(new HearthstoneReplayPanel(recording.Id, () => ShowDetail(g)));
                });
                launch.HorizontalAlignment = HorizontalAlignment.Left;
                launch.Margin = new Thickness(0, 2, 0, 8);
                _body.Children.Add(launch);
            }
            if (g.Available?.Count > 0)
                _body.Children.Add(Hint("本局在场种族：" + string.Join(" · ", g.Available)));

            var triggers = g.Turns?.SelectMany(t => t.Steps ?? new List<StepDoc>())
                .Where(s => s.Action == "trigger" && (g.LocalPlayerId <= 0 || s.PlayerId == g.LocalPlayerId))
                .GroupBy(s => s.CardId ?? s.EffectCardId ?? "?", StringComparer.Ordinal)
                .OrderByDescending(group => group.Count()).ToList();
            if (triggers?.Count > 0)
            {
                _body.Children.Add(Section("本局效果触发"));
                foreach (var group in triggers)
                    _body.Children.Add(Hint(NameOf(group.Key) + " × " + group.Count()));
            }

            var frames = new List<(int Turn, StepDoc Step)>();
            foreach (var turn in g.Turns ?? new List<TurnDoc>())
            {
                if (turn.Steps?.Count > 0)
                    frames.AddRange(turn.Steps.Select(step => (turn.Turn, step)));
                else
                {
                    foreach (var (cards, action) in new[] {
                        (turn.Played, "played"), (turn.Sold, "sold"),
                        (turn.Cast, "cast"), (turn.Golden, "golden") })
                        if (cards != null)
                            frames.AddRange(cards.Select(c => (turn.Turn, new StepDoc {
                                Action = action, CardId = c.CardId, Cost = c.Cost })));
                }
            }
            frames = frames.OrderBy(f => f.Turn).ToList();
            int maxTurn = LastTurn(g);
            var timeline = new List<(int Turn, int VisibleSteps, int VisibleSnapshots, int VisibleCombat, string At)>();
            for (int turn = 1; turn <= Math.Max(1, maxTurn); turn++)
            {
                var turnSteps = frames.Where(f => f.Turn == turn).ToList();
                var turnDoc = g.Turns?.FirstOrDefault(t => t.Turn == turn);
                var turnSnapshots = turnDoc?.Snapshots
                    ?? new List<TurnSnapshotDoc>();
                var combatSnapshots = turnDoc?.Combat ?? new List<CombatSnapshotDoc>();
                var marks = turnSteps.Select((item, index) => (At: item.Step.At ?? "99:99:99.999",
                        Kind: 0, Index: index))
                    .Concat(turnSnapshots.Select((item, index) => (At: item.At ?? "",
                        Kind: 1, Index: index)))
                    .Concat(combatSnapshots.Select((item, index) => (At: item.At ?? "",
                        Kind: 2, Index: index)))
                    .OrderBy(item => item.At, StringComparer.Ordinal)
                    .ThenBy(item => item.Kind).ToList();
                int visibleSteps = 0, visibleSnapshots = 0, visibleCombat = 0;
                timeline.Add((turn, 0, 0, 0, ""));
                foreach (var mark in marks)
                {
                    if (mark.Kind == 0) visibleSteps = Math.Max(visibleSteps, mark.Index + 1);
                    else if (mark.Kind == 1) visibleSnapshots = Math.Max(visibleSnapshots, mark.Index + 1);
                    else visibleCombat = Math.Max(visibleCombat, mark.Index + 1);
                    timeline.Add((turn, visibleSteps, visibleSnapshots, visibleCombat, mark.At));
                }
            }
            var timelineLabel = Hint("");
            _body.Children.Add(timelineLabel);
            int latestObservedTurn = Math.Max(
                Math.Max(frames.Count > 0 ? frames.Max(f => f.Turn) : 1,
                    g.Turns?.Where(t => t.Snapshots?.Count > 0).Select(t => t.Turn).DefaultIfEmpty(1).Max() ?? 1),
                Math.Max(g.Opponents?.Where(o => o.Players?.Count > 0).Select(o => o.Turn).DefaultIfEmpty(1).Max() ?? 1,
                    g.Turns?.Where(t => t.Combat?.Count > 0).Select(t => t.Turn).DefaultIfEmpty(1).Max() ?? 1));
            int initialFrame = timeline.FindLastIndex(f => f.Turn == latestObservedTurn);
            var slider = new Slider { Minimum = 0, Maximum = timeline.Count - 1, Value = Math.Max(0, initialFrame),
                TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0, 6, 0, 12) };
            _body.Children.Add(slider);
            var controls = new StackPanel { Orientation = Orientation.Horizontal };
            controls.Children.Add(Chip("上一步", false, () => slider.Value = Math.Max(0, slider.Value - 1)));
            Border play = null;
            play = Chip("▶ 播放", false, () =>
            {
                if (replayTimer.IsEnabled)
                {
                    replayTimer.Stop();
                    if (play.Child is TextBlock label) label.Text = "▶ 播放";
                }
                else
                {
                    if (slider.Value >= slider.Maximum) slider.Value = 0;
                    replayTimer.Start();
                    if (play.Child is TextBlock label) label.Text = "Ⅱ 暂停";
                }
            });
            play.Margin = new Thickness(8, 0, 0, 0);
            controls.Children.Add(play);
            var next = Chip("下一步", false, () => slider.Value = Math.Min(slider.Maximum, slider.Value + 1));
            next.Margin = new Thickness(8, 0, 0, 0);
            controls.Children.Add(next);
            _body.Children.Add(controls);
            var stage = new StackPanel();
            _body.Children.Add(stage);
            replayTimer.Tick += (s, e) =>
            {
                if (slider.Value >= slider.Maximum)
                {
                    replayTimer.Stop();
                    if (play.Child is TextBlock label) label.Text = "▶ 播放";
                }
                else slider.Value += 1;
            };
            void Draw(int index)
            {
                var frame = timeline[Math.Clamp(index, 0, timeline.Count - 1)];
                int turn = frame.Turn;
                stage.Children.Clear();
                var events = frames.Where(f => f.Turn == turn).ToList();
                timelineLabel.Text = "第 " + turn + " / " + maxTurn + " 回合 · 步骤 "
                    + frame.VisibleSteps + " / " + events.Count
                    + (string.IsNullOrEmpty(frame.At) ? "" : " · " + frame.At);
                if (events.Count == 0) stage.Children.Add(Hint("该回合没有记录到我方操作或效果触发"));
                else foreach (var action in events.Take(frame.VisibleSteps))
                    stage.Children.Add(ActionRow(action.Step, g.LocalPlayerId));
                var combatFrames = g.Turns?.FirstOrDefault(t => t.Turn == turn)?.Combat;
                if (combatFrames?.Count > 0 && frame.VisibleCombat > 0)
                {
                    var combat = combatFrames[Math.Clamp(frame.VisibleCombat - 1, 0, combatFrames.Count - 1)];
                    stage.Children.Add(Section("战斗回放 · 观测 " + frame.VisibleCombat + " / " + combatFrames.Count));
                    foreach (var side in combat.Players.OrderByDescending(p => p.Local))
                    {
                        string sideName = side.Local ? "我方" : (!string.IsNullOrWhiteSpace(side.Name)
                            ? side.Name : NameOf(side.Hero));
                        var formation = new StackPanel { Margin = new Thickness(0, 0, 0, 7) };
                        formation.Children.Add(new TextBlock { Text = sideName,
                            FontSize = 11, FontWeight = FontWeights.SemiBold,
                            Foreground = side.Local ? Skin.Accent : Skin.Muted,
                            Margin = new Thickness(2, 0, 0, 4) });
                        var board = new WrapPanel();
                        foreach (var minion in side.Board.OrderBy(m => m.Position))
                        {
                            string detail = minion.Attack + "/" + minion.Health;
                            if (minion.Keywords?.Count > 0) detail += " · " + string.Join(" ", minion.Keywords);
                            board.Children.Add(CardPicture(minion.CardId, detail, minion.Golden));
                        }
                        if (side.Board.Count == 0) formation.Children.Add(Hint("当前观测未读到战队"));
                        else formation.Children.Add(board);
                        stage.Children.Add(new Border { Child = formation, Background = Skin.SurfaceRaised,
                            CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 7, 9, 2),
                            Margin = new Thickness(0, 0, 0, 6) });
                    }
                }
                var snapshots = g.Turns?.FirstOrDefault(t => t.Turn == turn)?.Snapshots;
                if (snapshots?.Count > 0)
                {
                    var state = snapshots[Math.Clamp(frame.VisibleSnapshots - 1, 0, snapshots.Count - 1)];
                    stage.Children.Add(Section("本回合状态 · " + frame.VisibleSnapshots + " / " + snapshots.Count + " 次观测"));
                    var facts = new WrapPanel { Margin = new Thickness(0, 0, 0, 5) };
                    void Fact(string title, string value)
                    {
                        facts.Children.Add(new Border { Background = Skin.SurfaceRaised,
                            CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 5, 8, 5),
                            Margin = new Thickness(0, 0, 6, 6),
                            Child = new TextBlock { Text = title + " " + value, FontSize = 11,
                                Foreground = Skin.Text } });
                    }
                    if (state.Tier > 0) Fact("酒馆", state.Tier.ToString());
                    if (state.MaxGold > 0) Fact("金币", state.Gold + "/" + state.MaxGold);
                    if (state.GoldNextTurn != 0) Fact("下回合金币", state.GoldNextTurn.ToString("+0;-0;0"));
                    if (state.SpellAttack != 0 || state.SpellHealth != 0)
                        Fact("法强", state.SpellAttack + "/" + state.SpellHealth);
                    if (state.GemAttack != 0 || state.GemHealth != 0)
                        Fact("宝石加成", state.GemAttack + "/" + state.GemHealth);
                    if (state.ElementalAttack != 0 || state.ElementalHealth != 0)
                        Fact("元素加成", state.ElementalAttack + "/" + state.ElementalHealth);
                    foreach (var effect in state.Effects ?? new List<SnapshotEffectDoc>())
                        if (!string.IsNullOrWhiteSpace(effect.Text)) Fact(effect.Label ?? effect.Id ?? "效果", effect.Text);
                    stage.Children.Add(facts);
                    if (snapshots.Count > 1)
                    {
                        var history = new StackPanel();
                        foreach (var sample in snapshots)
                            history.Children.Add(Hint(sample.At + "  ·  金币 " + sample.Gold + "/" + sample.MaxGold
                                + "  ·  法强 " + sample.SpellAttack + "/" + sample.SpellHealth
                                + "  ·  宝石 " + sample.GemAttack + "/" + sample.GemHealth
                                + "  ·  元素 " + sample.ElementalAttack + "/" + sample.ElementalHealth
                                + "  ·  手牌 " + (sample.Hand?.Count ?? 0) + " 张"));
                        stage.Children.Add(new Expander { Header = "查看本回合状态变化", Content = history,
                            Foreground = Skin.Muted, Margin = new Thickness(0, 1, 0, 8) });
                    }
                    if (state.Hand?.Count > 0)
                    {
                        stage.Children.Add(Hint("本回合最后一次观测到的手牌"));
                        var hand = new WrapPanel { Margin = new Thickness(0, 5, 0, 6) };
                        foreach (var card in state.Hand)
                            hand.Children.Add(CardPicture(card.CardId, card.Cost > 0 ? card.Cost + "费" : null));
                        stage.Children.Add(hand);
                    }
                }
                stage.Children.Add(Section("本回合可见对手"));
                var seen = g.Opponents?.FirstOrDefault(o => o.Turn == turn)?.Players;
                if (seen == null || seen.Count == 0)
                    stage.Children.Add(Hint("此版本当时没有记录对手信息"));
                else foreach (var opponent in seen)
                {
                    var name = !string.IsNullOrEmpty(opponent.Name) ? opponent.Name : NameOf(opponent.Hero);
                    stage.Children.Add(Hint(name + " · 等级 " + (opponent.Tier > 0 ? opponent.Tier.ToString() : "未知")
                        + " · 三连 " + (opponent.Triples?.ToString() ?? "未知")));
                    if (CloudSync.SignedIn && !string.IsNullOrWhiteSpace(opponent.Name))
                    {
                        string lookup = opponent.Name;
                        stage.Children.Add(Chip("查看其公开历史", false, () => LoadShared(lookup)));
                    }
                    if (opponent.Board?.Count > 0)
                    {
                        var cards = new WrapPanel { Margin = new Thickness(0, 4, 0, 10) };
                        foreach (var minion in opponent.Board.OrderBy(m => m.Position))
                            cards.Children.Add(CardPicture(minion.CardId,
                                minion.Attack + "/" + minion.Health + " "
                                + string.Join(" ", minion.Keywords ?? new List<string>()), minion.Golden));
                        stage.Children.Add(cards);
                    }
                }
            }
            slider.ValueChanged += (s, e) => Draw((int)Math.Round(slider.Value));
            Draw((int)slider.Value);
            _body.Children.Add(Hint("拖动时间轴逐步回看战斗中的双方战队观测、日志事件和属性变化。战场画面按客户端读取频率采样，不是原版逐帧动画；箭头表示日志记录的指向或攻击目标。旧记录缺少的信息不会补造。"));
        }

        private void LoadShared(string alias)
        {
            _status.Text = "正在查找 " + alias + " 的公开历史…";
            CloudSync.FetchPublicHistory(alias, (raw, error) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (error != null) { _status.Text = error; return; }
                if (_sharedAlias == null) _beforeShared = _games;
                _sharedAlias = alias;
                _games = Deduplicate(SortDesc(raw.Select(TryParse).Where(g => g != null).ToList()));
                Render();
            })));
        }

        private void ReturnFromShared()
        {
            _sharedAlias = null;
            if (_beforeShared != null)
            {
                _games = _beforeShared;
                _beforeShared = null;
                Render();
            }
            else Load();
        }

        private FrameworkElement ActionRow(StepDoc step, int localPlayerId)
        {
            var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            string source = step.CardId ?? step.EffectCardId;
            row.Children.Add(CardPicture(source, null));
            var description = new StackPanel { VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(7, 0, 10, 0) };
            description.Children.Add(new TextBlock { Text = ActionLabel(step.Action),
                FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Skin.Accent });
            description.Children.Add(new TextBlock { Text = CardLabel(source, step.Action == "trigger" ? 0 : step.Cost),
                FontSize = 12, Foreground = Skin.Text, MaxWidth = 170, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrWhiteSpace(step.At))
                description.Children.Add(new TextBlock { Text = step.At,
                    FontSize = 9, Foreground = Skin.Muted });
            if (step.Action == "change")
            {
                string previous = step.OldValue?.ToString() ?? "?";
                description.Children.Add(new TextBlock { Text = ObservedTagLabel(step.Tag) + "  "
                        + previous + " → " + step.NewValue,
                    FontSize = 11, Foreground = Skin.Accent });
            }
            else if (step.PlayerId > 0 && localPlayerId > 0)
                description.Children.Add(new TextBlock { Text = step.PlayerId == localPlayerId ? "我方" : "对手",
                    FontSize = 10, Foreground = Skin.Muted });
            if (!string.IsNullOrWhiteSpace(step.EffectCardId) && step.EffectCardId != source)
                description.Children.Add(new TextBlock { Text = "效果：" + NameOf(step.EffectCardId),
                    FontSize = 10, Foreground = Skin.Muted, MaxWidth = 170,
                    TextWrapping = TextWrapping.Wrap });
            row.Children.Add(description);
            if (step.TargetEntityId > 0 && (step.Action != "change" || step.EntityId != step.TargetEntityId))
            {
                row.Children.Add(new TextBlock { Text = "→", FontSize = 18,
                    Foreground = Skin.Muted, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 9, 0) });
                if (!string.IsNullOrWhiteSpace(step.TargetCardId) && ResolveCard(step.TargetCardId) != null)
                    row.Children.Add(CardPicture(step.TargetCardId, null));
                string target = !string.IsNullOrWhiteSpace(step.TargetCardId)
                    ? NameOf(step.TargetCardId) : "实体 #" + step.TargetEntityId;
                if (step.TargetPlayer > 0 && localPlayerId > 0)
                    target += step.TargetPlayer == localPlayerId ? "（我方）" : "（对手）";
                row.Children.Add(new TextBlock { Text = target,
                    FontSize = 11, Foreground = Skin.Text, VerticalAlignment = VerticalAlignment.Center,
                    MaxWidth = 155, TextWrapping = TextWrapping.Wrap });
            }
            return new Border { Child = row, Background = Skin.SurfaceRaised,
                CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 7, 9, 4),
                Margin = new Thickness(0, 0, 0, 7) };
        }

        private FrameworkElement CardPicture(string cardId, string detail, bool golden = false)
        {
            golden |= cardId?.EndsWith("_G", StringComparison.Ordinal) == true;
            var card = ResolveCard(cardId);
            if (card == null) return Hint(cardId ?? "未知卡牌");
            var wrap = new StackPanel { Margin = new Thickness(0, 0, 7, 7) };
            var tile = new CardTile(card, _panel.Art, 68, golden);
            tile.Loaded += (s, e) => tile.Load();
            tile.Unloaded += (s, e) => tile.Unload();
            wrap.Children.Add(tile);
            if (!string.IsNullOrEmpty(detail))
                wrap.Children.Add(new TextBlock { Text = detail, MaxWidth = 90, TextWrapping = TextWrapping.Wrap,
                    FontSize = 10, Foreground = Skin.Muted });
            return wrap;
        }

        // ── 名字 ────────────────────────────────────────────────────────────────────────

        private Card ResolveCard(string externalId)
        {
            if (string.IsNullOrEmpty(externalId)) return null;
            var card = _panel?.Store?.ByExternalId(externalId);
            if (card == null && externalId.EndsWith("_G", StringComparison.Ordinal))
                card = _panel?.Store?.ByExternalId(externalId.Substring(0, externalId.Length - 2));
            return card;
        }

        private string NameOf(string externalId)
        {
            string name = ResolveCard(externalId)?.Name ?? externalId ?? "?";
            return externalId?.EndsWith("_G", StringComparison.Ordinal) == true
                ? "金色-" + name : name;
        }

        private static string ActionLabel(string action) => action switch
        {
            "played" => "打出",
            "sold" => "卖出",
            "cast" => "施放",
            "golden" => "金化",
            "trigger" => "效果触发",
            "target" => "选定目标",
            "change" => "可见属性变化",
            "attack" => "攻击",
            "summon" => "召唤/上场",
            "death" => "离场/死亡",
            _ => action ?? "?"
        };

        private static string ObservedTagLabel(string tag) => tag switch
        {
            "ATK" => "攻击", "HEALTH" => "生命", "DAMAGE" => "已受伤害",
            "ARMOR" => "护甲", "DIVINE_SHIELD" => "圣盾", "TAUNT" => "嘲讽",
            "WINDFURY" => "风怒", "POISONOUS" => "剧毒", "VENOMOUS" => "烈毒",
            "REBORN" => "复生", "STEALTH" => "潜行", _ => tag ?? "状态"
        };

        private string CardLabel(string cardId, int cost)
        {
            string name = NameOf(cardId);
            return cost > 0 ? name + "（" + cost + "费）" : name;
        }

        // ── 部件 ────────────────────────────────────────────────────────────────────────

        private TextBlock Section(string text) => new TextBlock
        {
            Text = text,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = Skin.B(Skin.GoldHot),
            Margin = new Thickness(0, 16, 0, 6)
        };

        private TextBlock Hint(string text) => new TextBlock
        {
            Text = text,
            FontSize = 12,
            Foreground = Skin.Muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0)
        };

        private Grid Head(string a, string b, string c)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
            Add(g, 0, a, Skin.Muted, HorizontalAlignment.Left);
            Add(g, 1, b, Skin.Muted, HorizontalAlignment.Right);
            Add(g, 2, c, Skin.Muted, HorizontalAlignment.Right);
            return g;

            static void Add(Grid g, int col, string text, Brush brush, HorizontalAlignment align)
            {
                var tb = new TextBlock { Text = text, FontSize = 11, Foreground = brush, HorizontalAlignment = align };
                Grid.SetColumn(tb, col);
                g.Children.Add(tb);
            }
        }

        private FrameworkElement LineRow(string a, string b, string c)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
            var ta = new TextBlock { Text = a, FontSize = 12, Foreground = Skin.Text, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(ta, 0);
            g.Children.Add(ta);
            var tb = new TextBlock { Text = b, FontSize = 12, Foreground = Skin.Muted, HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetColumn(tb, 1);
            g.Children.Add(tb);
            var tc = new TextBlock { Text = c, FontSize = 12, Foreground = Skin.Muted, HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetColumn(tc, 2);
            g.Children.Add(tc);
            return g;
        }

        private Border Chip(string text, bool active, Action click)
        {
            var chip = new Border
            {
                Background = active ? Skin.Alpha(Skin.Gold, 0x34) : Skin.SurfaceRaised,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(11, 6, 11, 6),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 12,
                    Foreground = active ? Skin.Accent : Skin.Muted
                }
            };
            chip.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); };
            return chip;
        }

        // ── 记录的形状（和 Game/PlayLog.cs 写出的 JSON 一一对应）──────────────────────────

        private sealed class GameDoc
        {
            [JsonPropertyName("startedAt")] public string StartedAt { get; set; }
            [JsonPropertyName("hero")] public string Hero { get; set; }
            [JsonPropertyName("duos")] public bool Duos { get; set; }
            [JsonPropertyName("localPlayerId")] public int LocalPlayerId { get; set; }
            [JsonPropertyName("place")] public int Place { get; set; }
            [JsonPropertyName("tier")] public int Tier { get; set; }
            [JsonPropertyName("lastTurn")] public int LastTurn { get; set; }
            [JsonPropertyName("replayId")] public string ReplayId { get; set; }
            [JsonPropertyName("available")] public List<string> Available { get; set; }
            [JsonPropertyName("banned")] public List<string> Banned { get; set; }
            [JsonPropertyName("final")] public bool Final { get; set; }
            [JsonPropertyName("turns")] public List<TurnDoc> Turns { get; set; }
            [JsonPropertyName("opponents")] public List<OpponentTurnDoc> Opponents { get; set; }
        }

        private static int LastTurn(GameDoc g) => Math.Max(g.LastTurn,
            g.Turns?.Count > 0 ? g.Turns.Max(t => t.Turn) : 0);

        private sealed class OpponentTurnDoc
        {
            [JsonPropertyName("turn")] public int Turn { get; set; }
            [JsonPropertyName("players")] public List<OpponentDoc> Players { get; set; }
        }

        private sealed class OpponentDoc
        {
            public int PlayerId { get; set; }
            public string Hero { get; set; }
            public string Name { get; set; }
            public int Tier { get; set; }
            public int? Triples { get; set; }
            public List<BoardDoc> Board { get; set; }
        }

        private sealed class BoardDoc
        {
            public string CardId { get; set; }
            public int Attack { get; set; }
            public int Health { get; set; }
            public bool Golden { get; set; }
            public int Position { get; set; }
            public List<string> Keywords { get; set; }
        }

        private sealed class TurnDoc
        {
            [JsonPropertyName("Turn")] public int Turn { get; set; }
            [JsonPropertyName("Steps")] public List<StepDoc> Steps { get; set; }
            [JsonPropertyName("Snapshots")] public List<TurnSnapshotDoc> Snapshots { get; set; }
            [JsonPropertyName("Combat")] public List<CombatSnapshotDoc> Combat { get; set; }
            [JsonPropertyName("Played")] public List<CardRef> Played { get; set; }
            [JsonPropertyName("Sold")] public List<CardRef> Sold { get; set; }
            [JsonPropertyName("Cast")] public List<CardRef> Cast { get; set; }
            [JsonPropertyName("Golden")] public List<CardRef> Golden { get; set; }
        }

        private sealed class CombatSnapshotDoc
        {
            public string At { get; set; }
            public List<CombatPlayerSnapshotDoc> Players { get; set; }
        }

        private sealed class CombatPlayerSnapshotDoc
        {
            public int PlayerId { get; set; }
            public string Name { get; set; }
            public string Hero { get; set; }
            public bool Local { get; set; }
            public List<CombatMinionSnapshotDoc> Board { get; set; }
        }

        private sealed class CombatMinionSnapshotDoc
        {
            public int EntityId { get; set; }
            public string CardId { get; set; }
            public int Attack { get; set; }
            public int Health { get; set; }
            public bool Golden { get; set; }
            public int Position { get; set; }
            public List<string> Keywords { get; set; }
        }

        private sealed class StepDoc
        {
            [JsonPropertyName("Action")] public string Action { get; set; }
            [JsonPropertyName("CardId")] public string CardId { get; set; }
            [JsonPropertyName("Cost")] public int Cost { get; set; }
            [JsonPropertyName("EffectCardId")] public string EffectCardId { get; set; }
            [JsonPropertyName("EntityId")] public int EntityId { get; set; }
            [JsonPropertyName("PlayerId")] public int PlayerId { get; set; }
            [JsonPropertyName("TargetEntityId")] public int TargetEntityId { get; set; }
            [JsonPropertyName("TargetCardId")] public string TargetCardId { get; set; }
            [JsonPropertyName("TargetPlayer")] public int TargetPlayer { get; set; }
            [JsonPropertyName("Tag")] public string Tag { get; set; }
            [JsonPropertyName("OldValue")] public int? OldValue { get; set; }
            [JsonPropertyName("NewValue")] public int NewValue { get; set; }
            [JsonPropertyName("At")] public string At { get; set; }
        }

        private sealed class TurnSnapshotDoc
        {
            public string At { get; set; }
            public int Tier { get; set; }
            public int Gold { get; set; }
            public int MaxGold { get; set; }
            public int GoldNextTurn { get; set; }
            public int SpellAttack { get; set; }
            public int SpellHealth { get; set; }
            public int GemAttack { get; set; }
            public int GemHealth { get; set; }
            public int ElementalAttack { get; set; }
            public int ElementalHealth { get; set; }
            public List<SnapshotEffectDoc> Effects { get; set; }
            public List<CardRef> Hand { get; set; }
        }

        private sealed class SnapshotEffectDoc
        {
            public string Id { get; set; }
            public string Label { get; set; }
            public string Text { get; set; }
        }

        private sealed class CardRef
        {
            [JsonPropertyName("CardId")] public string CardId { get; set; }
            [JsonPropertyName("Cost")] public int Cost { get; set; }
        }
    }

    /// <summary>The settings window's chips know this trick; the stats window needs it too.</summary>
    internal static class ChipRelight
    {
        public static void Relight(this Border chip, bool active)
        {
            chip.Background = active ? Skin.Alpha(Skin.Gold, 0x34) : Skin.SurfaceRaised;
            if (chip.Child is TextBlock t)
                t.Foreground = active ? Skin.Accent : Skin.Muted;
        }
    }
}
