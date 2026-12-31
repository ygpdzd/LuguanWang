using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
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
    internal sealed partial class StatsWindow : Window
    {
        public static void ShowFor(CodexPanel panel)
        {
            SettingsWindow.ShowFor(panel, "history");
        }

        public static UIElement CreateEmbedded(CodexPanel panel, HistorySelection selection = null)
        {
            var view = new StatsWindow(panel);
            var root = (FrameworkElement)view.Content;
            root.Loaded += Start;
            root.Unloaded += (_, _) => { view._request++; view.ClearRoundNavigation(); };
            void Start(object sender, RoutedEventArgs args)
            {
                root.Loaded -= Start;
                view.LoadLocal(selection);
            }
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
        private Border _localChip, _cloudChip, _watchChip;
        private int _request;
        private readonly ScrollViewer _scroll;
        private void ClearRoundNavigation()
        {
            _roundItems.Children.Clear();
            _roundBack.Content = null;
            _roundNav.Visibility = Visibility.Collapsed;
        }
        private int _source;                                  // 0 = 本地，1 = 云端
        private List<GameDoc> _games = new List<GameDoc>();
        private List<GameDoc> _beforeShared;
        private bool? _duosFilter;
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

            var root = new Grid { Margin = new Thickness(32, 28, 32, 22), Background = Skin.Canvas };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var heading = new StackPanel();
            heading.Children.Add(new TextBlock { Text = "历史战绩", FontSize = 23,
                FontWeight = FontWeights.SemiBold, Foreground = Skin.Text });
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
            _watchChip = Chip("观战记录", _source == 2, () => PickSource(2));
            _watchChip.Margin = new Thickness(8, 0, 0, 0);
            chips.Children.Add(_watchChip);
            chips.Children.Add(_cloudChip);
            chips.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetRow(chips, 0);
            root.Children.Add(chips);

            Grid.SetRow(_status, 2);
            root.Children.Add(_status);

            var scroll = _scroll = new ScrollViewer
            {
                Content = _body,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Margin = new Thickness(0, 4, 0, 0)
            };
            var workspace = new DockPanel();
            _roundRail.Content = _roundItems;
            _roundRail.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = Skin.ScrollBar;
            DockPanel.SetDock(_roundBack, Dock.Top);
            _roundNav.Children.Add(_roundBack);
            _roundNav.Children.Add(_roundRail);
            workspace.Children.Add(_roundNav);
            workspace.Children.Add(scroll);
            Grid.SetRow(workspace, 3);
            root.Children.Add(workspace);

            scroll.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = Skin.ScrollBar;
            Content = root;
        }

        private void PickSource(int source)
        {
            if (source == 1 && !CloudSync.SignedIn) return;
            ClearRoundNavigation();
            _source = source;
            _localChip.Relight(_source == 0);
            _cloudChip.Relight(_source == 1);
            _watchChip.Relight(_source == 2);
            Load();
        }

        private void Load()
        {
            if (_source == 2) LoadWatched();
            else if (_source == 0) LoadLocal(); else LoadCloud();
        }

        private async void LoadWatched()
        {
            var request = ++_request;
            _sharedAlias = null;
            _body.Children.Clear();
            _status.Text = "正在读取本机观战记录…";
            try
            {
                var rows = await Task.Run(() => Directory.Exists(PlayRecorder.WatchDirectory)
                    ? Directory.EnumerateFiles(PlayRecorder.WatchDirectory, "*.json")
                        .OrderByDescending(path => path).Select(path => ReadFragment(path, false))
                        .Where(g => g?.Spectator == true && g.Turns != null).Select(PrepareHistory).ToList()
                    : new List<GameDoc>());
                if (request != _request) return;
                _games = rows;
                Render();
            }
            catch (Exception e) { if (request == _request) _status.Text = e.Message; }
        }

        // ── 数据 ────────────────────────────────────────────────────────────────────────

        private static string GamesDir() => RecordPaths.Games;

        private static GameDoc ReadGame(string file, bool useIndex = true)
        {
            var game = ValidGame(ReadFragment(file, useIndex));
            return useIndex ? PrepareHistory(game) : game;
        }

        private static GameDoc ReadFragment(string file, bool useIndex = true)
        {
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var game = JsonSerializer.Deserialize<GameDoc>(stream);
                if (useIndex && game?.Turns != null)
                {
                    RestoreRounds(game, file);
                    game.Duos |= game.Turns.Any(t => t.Opening?.Any(side => side.Teammate) == true);
                }
                return game;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
        }

        internal static bool IsProbeFile(string file) => ReadFragment(file,false) is {} game && IsSyntheticProbe(game);
        private static List<GameDoc> ReadLocalGames() => Match.HistoryScoreboard.History(GamesDir())
            .Select(r => new GameDoc { StartedAt=r.StartedAt, Hero=r.Hero, Duos=r.Duos, Final=true,
                Place=r.Place, LastTurn=r.Turn, RatingBefore=r.Rating.Before, RatingAfter=r.Rating.After,
                RatingChange=r.Rating.Change, Files=r.Files, ActionCount=r.Actions }).ToList();

        private static GameDoc ExpandGame(GameDoc summary) => summary.Files == null ? summary :
            ReadMatches(summary.Files).FirstOrDefault(g=>GameKey(g)==GameKey(summary));

        private async void OpenGame(GameDoc summary)
        {
            if (summary.Files == null) { ShowDetail(summary); return; }
            int request=++_request;
            _status.Text="正在读取本局…";
            try {
                var game=await Task.Run(()=>ExpandGame(summary));
                if (request!=_request) return;
                if (game!=null) ShowDetail(game);
                else _status.Text="本局记录已变化，请刷新战绩";
            } catch(Exception ex) { if(request==_request) _status.Text=ex.Message; }
        }

        private static List<GameDoc> ReadMatches(IEnumerable<string> files) =>
            Deduplicate(files.Select(file => ReadFragment(file)).Where(g => g != null).ToList());

        private async void LoadLocal(HistorySelection selection = null)
        {
            int request = ++_request;
            _sharedAlias = null;
            _body.Children.Clear();
            _status.Text = "读取中…";
            try
            {
                // The scoreboard passes only the files in this match, including reconnects.
                bool Selected(GameDoc game) => selection != null && game.StartedAt == selection.StartedAt &&
                    game.Hero == selection.Hero && game.Duos == selection.Duos;
                if (selection?.Files is { Length: > 0 } files)
                {
                    var game = await Task.Run(() => ReadMatches(files).FirstOrDefault(Selected));
                    if (request != _request) return;
                    if (game != null)
                    {
                        ShowDetail(game, direct: true);
                        return;
                    }
                }
                var games = await Task.Run(ReadLocalGames);
                if (request != _request) return;
                _games = games;
                if (selection != null && games.FirstOrDefault(Selected) is { } chosen)
                    OpenGame(chosen);
                else Render();
            }
            catch (Exception e)
            {
                if (request != _request) return;
                _status.Text = "无法读取战绩";
                Diag.Log.Write("history load: " + e);
            }
        }

        private void LoadCloud()
        {
            int request = ++_request;
            _sharedAlias = null;
            _body.Children.Clear();
            _status.Text = "云端加载中…";
            CloudSync.FetchMyGames((list, err) =>
            {
                // CloudSync invokes both callbacks on its worker. Only publish the result on the UI thread.
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (request != _request) return;
                    if (err != null) { _status.Text = err; return; }
                    _games = ParseGames(list);
                    Render();
                }));
            });
        }

        private static List<GameDoc> ParseGames(List<string> raw) => raw == null ? new()
            : Deduplicate(raw.Select(TryParse).Where(g => g != null).ToList());

        private static GameDoc TryParse(string raw)
        {
            try
            {
                return JsonSerializer.Deserialize<GameDoc>(raw);
            }
            catch (JsonException) { return null; }
        }

        private static GameDoc ValidGame(GameDoc g) => g != null && !g.Spectator && g.Final && g.Place is >= 1 and <= 8
            && !string.IsNullOrWhiteSpace(g.Hero) && g.Hero != "?" && !IsSyntheticProbe(g) ? g : null;

        private static List<GameDoc> Deduplicate(List<GameDoc> games)
        {
            var fragments = games.Where(g => ValidGame(g) != null || (!g.Final && g.Turns?.Count > 0))
                .GroupBy(GameKey, StringComparer.Ordinal).Select(group => group.OrderByDescending(g => g.Final)
                    .ThenByDescending(g => g.Rating.After.HasValue).First());
            return HistoryPart.Completed(fragments, DescribePart)
                .Select(parts => PrepareHistory(MergeMatch(parts))).ToList();
        }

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
            ClearRoundNavigation();
            _scroll.ScrollToTop();
            _body.Children.Clear();
            if (_source == 2 && _sharedAlias == null)
            {
                _status.Text = $"观战 { _games.Count } 局 · 仅保存在本机";
                if (_games.Count == 0) _body.Children.Add(Hint("进入好友的观战对局后，这里会记录可见的回合和出牌。"));
                foreach (var row in _games)
                    _body.Children.Add(GameRow(row, row.Turns.Sum(t => t.Steps?.Count ?? 0)));
                return;
            }
            if (_sharedAlias != null)
            {
                var back = Chip("← 返回我的战绩", false, ReturnFromShared);
                back.HorizontalAlignment = HorizontalAlignment.Left;
                _body.Children.Add(back);
                _body.Children.Add(Hint("公开昵称：" + _sharedAlias + "。昵称未经游戏账号验证，同名记录可能来自不同玩家。"));
            }
            _duosFilter ??= _games.FirstOrDefault()?.Duos ?? _panel.CurrentMatch?.Duos ?? false;
            var modes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            foreach (bool duo in new[] { false, true })
            {
                string name = duo ? "双打" : "单打";
                var mode = Chip($"{name}   {_games.Count(g => g.Duos == duo)}", _duosFilter == duo,
                    () => { _duosFilter = duo; Render(); });
                mode.Margin = new Thickness(0, 0, 8, 0);
                modes.Children.Add(mode);
            }
            var finals = _games.Where(g => g.Duos == _duosFilter && g.Place > 0).ToList();
            var top = new DockPanel();
            if (_sharedAlias == null)
            {
                var score = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 4, 0) };
                score.Children.Add(Skin.Label("当前分数", 12, Skin.Muted));
                var points = Skin.Title("", 21);
                points.Foreground = Skin.Accent;
                points.Margin = new Thickness(9, 0, 0, 0);
                void RefreshScore()
                {
                    int? live = _source == 0 ? (_duosFilter == true ? _panel.Ratings.Duos : _panel.Ratings.Solo) : null;
                    points.Text = (live ?? finals.FirstOrDefault()?.Rating.After)?.ToString(CultureInfo.InvariantCulture) ?? "—";
                }
                RefreshScore();
                points.Loaded += (_, _) => { _panel.RatingsChanged += RefreshScore; RefreshScore(); };
                points.Unloaded += (_, _) => _panel.RatingsChanged -= RefreshScore;
                score.Children.Add(points);
                DockPanel.SetDock(score, Dock.Right);
                top.Children.Add(score);
            }
            top.Children.Add(modes);
            _body.Children.Add(top);
            if (_games.Count == 0) { RenderEmpty(); return; }
            if (finals.Count == 0)
            {
                _status.Text = "";
                _body.Children.Add(Hint(_duosFilter == true ? "暂无双打战绩" : "暂无单打战绩"));
                return;
            }
            int games = finals.Count;
            double avgPlace = games > 0 ? finals.Average(g => g.Place) : 0;
            int wins = finals.Count(g => g.Place == 1);
            var knownTurns = finals.Select(LastTurn).Where(turn => turn > 0).ToList();
            string lastTurn = knownTurns.Count > 0 ? knownTurns.Max().ToString(CultureInfo.InvariantCulture) : "—";
            _status.Text = _sharedAlias == null ? "" : $"公开历史 · {games} 局";

            var summary = new Grid { Margin = new Thickness(0, 17, 4, 4) };
            for (int i = 0; i < 4; i++) summary.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            SummaryCard(summary, 0, "总对局", games.ToString(CultureInfo.InvariantCulture));
            SummaryCard(summary, 1, "平均名次", avgPlace.ToString("F2", CultureInfo.InvariantCulture));
            SummaryCard(summary, 2, "第一名", wins.ToString(CultureInfo.InvariantCulture));
            SummaryCard(summary, 3, "最晚回合", lastTurn);
            _body.Children.Add(summary);

            _body.Children.Add(Section("最近对局"));
            _body.Children.Add(Page(finals.Count, index =>
            {
                var g = finals[index];
                int actions = g.Turns?.Sum(t => t.Steps?.Count
                    ?? (t.Played?.Count ?? 0) + (t.Sold?.Count ?? 0) + (t.Cast?.Count ?? 0)) ?? 0;
                return GameRow(g, g.ActionCount ?? actions);
            }, last: false));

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
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var place = new Border { Width = 34, Height = 38,
                Child = new TextBlock { Text = g.Spectator ? "观" : "#" + g.Place, FontSize = 17,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = g.Place == 1 ? Skin.Accent : Skin.Text,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center } };
            line.Children.Add(place);
            var avatar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            AddThumb(avatar, g.Hero, allowArtOnly: true);
            Grid.SetColumn(avatar, 1); line.Children.Add(avatar);
            var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            copy.Children.Add(new TextBlock { Text = (g.Spectator ? (g.WatchedName ?? "未知玩家") + " · " : "") + NameOf(g.Hero), FontSize = 13,
                FontWeight = FontWeights.SemiBold, Foreground = Skin.Text,
                TextTrimming = TextTrimming.CharacterEllipsis });
            copy.Children.Add(new TextBlock { Text = (g.Duos ? "双打" : "单打") + " · "
                + LastTurn(g) + " 回合 · " + actions + " 条记录",
                FontSize = 11, Foreground = Skin.Muted, Margin = new Thickness(0, 3, 0, 0) });
            Grid.SetColumn(copy, 2); line.Children.Add(copy);
            copy.Children.Add(new TextBlock { Text = g.StartedAt ?? "", FontSize = 11,
                Foreground = Skin.Muted, Margin = new Thickness(0, 2, 0, 0) });
            var result = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var score = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var delta = Skin.Label(g.Rating.Delta, 18, g.Rating.Color);
            delta.FontWeight = FontWeights.SemiBold;
            delta.TextAlignment = TextAlignment.Right;
            score.Children.Add(delta);
            if (g.Rating.After.HasValue)
            {
                var progress = Skin.Label(g.Rating.Progress, 12, Skin.Muted);
                progress.TextAlignment = TextAlignment.Right;
                score.Children.Add(progress);
            }
            if (!g.Spectator) result.Children.Add(score);
            result.Children.Add(Skin.Label("    ›", 18, Skin.Muted));
            Grid.SetColumn(result, 3); line.Children.Add(result);
            var row = new Border
            {
                Background = Skin.Surface,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(13, 10, 13, 10),
                Margin = new Thickness(0, 0, 0, 7),
                Cursor = Cursors.Hand,
                Child = line
            };
            row.MouseLeftButtonUp += (s, e) => { e.Handled = true; OpenGame(g); };
            row.MouseEnter += (s, e) => row.Background = Skin.SurfaceRaised;
            row.MouseLeave += (s, e) => row.Background = Skin.Surface;
            return row;
        }

        /// <summary>One game, turn by turn, in the order things happened.</summary>
        private void ShowDetail(GameDoc g, bool direct = false)
        {
            ClearRoundNavigation();
            _status.Text = "";
            _scroll.ScrollToTop();
            _body.Children.Clear();
            _duosFilter = g.Duos;
            var back = Chip(g.Spectator ? "‹  观战记录" : g.Duos ? "‹  双打战绩" : "‹  单打战绩", false, () => { _request++; ClearRoundNavigation(); if (direct) LoadLocal(); else Render(); });
            back.HorizontalAlignment = HorizontalAlignment.Left;
            _roundNav.Visibility = Visibility.Visible;
            back.Margin = new Thickness(0, 0, 0, 8);
            _roundBack.Content = back;

            string label = (g.Spectator ? "观战 · " + (g.WatchedName ?? "未知玩家") + " · " : "") +
                NameOf(g.Hero) + (g.Duos ? "（双打）" : "（单打）") + (g.Spectator ? "" : " · 第" + g.Place + "名")
                + " · " + g.StartedAt;
            var title = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            _body.Children.Add(title);
            var opening = new StackPanel();
            _body.Children.Add(opening);
            var extra = new StackPanel();
            var allSteps = g.Turns?.SelectMany(t => t.Steps ?? new List<StepDoc>()).ToList()
                ?? new List<StepDoc>();
            var triggers = allSteps.Where(s => s.Action == "trigger" && !SystemTrigger(s)
                    && (g.LocalPlayerId <= 0 || s.PlayerId == g.LocalPlayerId))
                .GroupBy(s => s.CardId ?? s.EffectCardId ?? "?").OrderByDescending(group => group.Count()).ToList();
            var overview = new WrapPanel { Margin = new Thickness(0, 5, 0, 5) };
            foreach (var (caption, value) in new[] {
                ("最晚回合", LastTurn(g)),
                ("打出", allSteps.Count(s => s.Action == "played")),
                ("法术出牌", allSteps.Count(s => s.Action == "cast")),
                ("自动施放", allSteps.Count(s => s.Action == "autoCast")),
                ("三连", allSteps.Count(s => s.Action == "triple")),
                ("点金", allSteps.Sum(s => s.Gilds?.Count ?? (s.Action == "gild" ? 1 : 0))),
                ("已确认额外施放", allSteps.Sum(s => Math.Max(0, s.Resolutions - 1))),
                ("有目标", allSteps.Count(HasAim)),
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
            extra.Children.Add(overview);
            var contributions = AuraGroups(allSteps);
            if (contributions.Count > 0)
            {
                extra.Children.Add(Skin.Label("光环贡献 · 来源按日志推断", 12, Skin.Muted));
                foreach (var aura in contributions)
                {
                    var row = new WrapPanel { Margin = new Thickness(0, 5, 0, 2) };
                    AddThumb(row, AuraArt(aura.Source), false, 28);
                    row.Children.Add(Skin.Label(AuraName(aura.Source) + (aura.Kind == "cast" ? $"  ·  {aura.Base} 张法术" : "") + "  ·  " + AuraAmount(aura), 12, Skin.Accent));
                    extra.Children.Add(row);
                }
            }
            var tools = new WrapPanel { Margin = new Thickness(0, 2, 0, 6) };
            var replay = Chip("原始回放", false, async () =>
            {
                var id = g.ReplayId;
                if (string.IsNullOrWhiteSpace(id))
                {
                    _status.Text = "查找录制…";
                    id = await Task.Run(() => ReplayWatcher.Find(g.StartedAt, g.Hero, g.Place)?.Id);
                    if (_roundBack.Content != back) return;
                    _status.Text = string.IsNullOrEmpty(id) ? "未找到本机录制，可使用下方时间轴。" : "";
                    if (string.IsNullOrEmpty(id)) return;
                }
                _body.Children.Clear();
                ClearRoundNavigation();
                _body.Children.Add(new HearthstoneReplayPanel(id, () => ShowDetail(g, direct)));
            });
            int currentTurn = Math.Max(1,LastTurn(g));
            var last = g.Turns?.FirstOrDefault(t => t.Turn == currentTurn);
            var finalBoard = last?.RecruitBoard ?? (g.Duos && !g.SeatAware ? null :
                last?.Opening?.FirstOrDefault(s => s.Local && !s.Teammate &&
                    (g.LocalPlayerId <= 0 || s.PlayerId == g.LocalPlayerId))?.Board);
            if (!g.Spectator && finalBoard is { Count: > 0 and <= 7 })
            {
                var ordered = finalBoard.OrderBy(m => m.Position).ToArray();
                var ids = ordered.Select(m => string.IsNullOrEmpty(m.CardId) ? "" : CombatLog.PrintedId(m.CardId)).ToList();
                int gold = ordered.Select((m,i) => m.Golden ? 1 << i : 0).Sum();
                string buildName = NameOf(g.Hero) + " · " + currentTurn + "回合";
                var save = Chip("保存最终阵容", false, () =>
                {
                    if (ids.Any(id => _panel.Store.ByExternalId(id) is not { IsMinion:true }))
                    { _status.Text = "有未识别的随从，无法完整保存阵容"; return; }
                    var b = new MinionBuild { Name = buildName, Cards = ids, GoldenMask = gold };
                    var code = BuildLibrary.Code(b);
                    if (!BuildLibrary.All().Any(x => BuildLibrary.Code(x) == code) &&
                        !BuildLibrary.Add(buildName, ids, 3, "", gold)) { _status.Text = "阵容保存失败"; return; }
                    try { Clipboard.SetText(code); _status.Text = "阵容已保存，阵容码已复制"; }
                    catch (System.Runtime.InteropServices.COMException) { _status.Text = "已保存，可在「阵容」中复制阵容码"; }
                });
                DockPanel.SetDock(save, Dock.Right);
                title.Children.Add(save);
            }
            if (_source==0 && _sharedAlias==null) {
                var lab=Chip("模拟与回放",false,()=>ShowLab(g,currentTurn,direct));
                DockPanel.SetDock(lab,Dock.Right); title.Children.Add(lab);
            }
            DockPanel.SetDock(replay, Dock.Right);
            if (!g.Spectator) title.Children.Add(replay);
            title.Children.Add(new TextBlock { Text = label, Foreground = Skin.Text, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold, FontSize = 13 });
            if (g.Available?.Count > 0)
                tools.Children.Add(new TextBlock { Text = string.Join("  ·  ", g.Available.Select(Tribes.Name)),
                    Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    FontSize = 12, Foreground = Skin.Muted });
            extra.Children.Add(tools);
            if (triggers.Count > 0)
                extra.Children.Add(Fold((g.LocalPlayerId <= 0 ? "本局触发" : "我方触发") + "  ·  " + triggers.Sum(x => x.Count()) + " 次", () =>
                {
                    var summary = new WrapPanel();
                    foreach (var group in triggers)
                        summary.Children.Add(new TextBlock { Text = NameOf(group.Key) + "  ×" + group.Count(),
                            Foreground = Skin.Text, Margin = new Thickness(8, 4, 10, 4), FontSize = 12 });
                    return summary;
                }));

            var frames = new List<(int Turn, StepDoc Step)>();
            foreach (var turn in g.Turns ?? new List<TurnDoc>())
            {
                if (turn.Steps?.Count > 0)
                    frames.AddRange(turn.Steps.Select(step => (turn.Turn, step)));
                else
                {
                    foreach (var (cards, action) in new[] {
                        (turn.Played, "played"), (turn.Sold, "sold"),
                        (turn.Cast, "cast") })
                        if (cards != null)
                            frames.AddRange(cards.Select(c => (turn.Turn, new StepDoc {
                                Action = action, CardId = c.CardId, Cost = c.Cost })));
                }
            }
            int maxTurn = Math.Max(1, LastTurn(g));
            var byTurn = frames.ToLookup(f => f.Turn, f => f.Step);
            var phaseBar = new WrapPanel { Margin = new Thickness(0, 5, 0, 4) };
            _body.Children.Add(phaseBar);
            var contributionsBar = new WrapPanel();
            _body.Children.Add(contributionsBar);
            var chartHost = new Border { Margin = new Thickness(0, 7, 0, 5) };
            _body.Children.Add(chartHost);

            var stage = new StackPanel();
            var buttons = new Border[maxTurn + 1];
            var docs = Enumerable.Range(0, maxTurn + 1).Select(n => g.Turns?.FirstOrDefault(t => t.Turn == n)).ToArray();
            var lineups = Enumerable.Range(0, maxTurn + 1).Select(n => OpeningSides(g, docs[n], n)).ToArray();
            for (int i = 1; i <= maxTurn; i++)
            {
                int number = i;
                var enemy = RoundOpponent(docs[i], lineups[i]);
                buttons[i] = RoundButton(i, docs[i], g.Hero, enemy?.Hero, () => SelectTurn(number));
                _roundItems.Children.Add(buttons[i]);
            }
            _body.Children.Add(stage);
            _body.Children.Add(Fold("整局统计", () => extra));
            void SelectTurn(int turn)
            {
                buttons[currentTurn].Background = Skin.Surface;
                currentTurn = turn;
                buttons[turn].Background = Skin.Alpha(Skin.Gold, 0x35);
                buttons[turn].BringIntoView();
                _scroll.ScrollToTop();
                ShowOpening(opening, g, docs[turn], lineups[turn]);
                var groups = PhaseGroups(byTurn[turn], docs[turn]);
                void SelectPhase(string phase, string eventFilter = "key", int? position = null, bool focusActions = false)
                {
                    PhaseTimeline clock = null;
                    phaseBar.Children.Clear();
                    foreach (string item in groups.Keys)
                    {
                        var tab = Chip(PhaseName(item), item == phase, () => SelectPhase(item));
                        tab.Margin = new Thickness(0, 0, 7, 0);
                        phaseBar.Children.Add(tab);
                    }
                    var raw = groups[phase];
                    var counts = raw.GroupBy(EventKind).ToDictionary(group => group.Key, group => group.Count());
                    int gildCount = raw.Count(IsGild);
                    if (gildCount > 0) counts["gild"] = gildCount;
                    int keyCount = raw.Count(Highlight), aimCount = raw.Count(HasAim);
                    var auras = AuraGroups(raw);
                    var auraFilters = auras.Select(AuraKey).ToHashSet();
                    string active = eventFilter;
                    if (active == "aim" ? aimCount == 0 : active is not ("key" or "all") && !counts.ContainsKey(active) && !auraFilters.Contains(active))
                        active = "key";
                    if (active == "key" && keyCount == 0) active = "all";
                    void Filter(Panel host, string id, string title, int? count = null)
                    {
                        if (count == 0) return;
                        string caption = count == null ? title : $"{title}  {count}" + (id == "cast" ? " 张" : "");
                        var chip = Chip(caption, id == active, () => SelectPhase(phase, id, clock.Position, clock.FocusActions));
                        chip.Margin = new Thickness(0, 0, 5, 4);
                        if (host != phaseBar)
                        {
                            chip.Padding = new Thickness(7, 4, 7, 4);
                            if (chip.Child is TextBlock label) label.FontSize = 11;
                        }
                        host.Children.Add(chip);
                    }
                    Filter(phaseBar, "key", "关键事件", keyCount);
                    Filter(phaseBar, "all", "全部事件", raw.Count);
                    Filter(phaseBar, "aim", "有目标", aimCount);
                    contributionsBar.Children.Clear();
                    if (auras.Count > 0)
                    {
                        contributionsBar.Children.Add(Skin.Label("光环贡献（推断）  ", 11, Skin.Muted));
                        foreach (var aura in auras)
                            Filter(contributionsBar, AuraKey(aura), AuraName(aura.Source) + " · " + AuraAmount(aura));
                    }
                    var events = active switch
                    {
                        "all" => raw,
                        "key" => raw.Where(Highlight).ToList(),
                        "aim" => raw.Where(HasAim).ToList(),
                        "gild" => raw.Where(IsGild).ToList(),
                        _ when active.StartsWith("aura:", StringComparison.Ordinal) => raw.Where(step => step.Aura != null && AuraKey(step.Aura) == active).ToList(),
                        _ => raw.Where(step => EventKind(step) == active).ToList()
                    };
                    var turnDoc = docs[turn];
                    clock = new PhaseTimeline(turnDoc, phase, raw, events, active) { FocusActions = focusActions };
                    var stream = new StackPanel();
                    var state = new StackPanel();
                    stage.Children.Clear();
                    stage.Children.Add(stream);
                    stage.Children.Add(state);
                    chartHost.Child = TimelineView(clock, position, stream, g.LocalPlayerId,
                        (id, at) => SelectPhase(phase, id, at, clock.FocusActions), sample =>
                    {
                        state.Children.Clear();
                        DrawState(turn, phase == "recruit" ? sample : 0, phase == "combat" ? sample : 0, state);
                    });
                }
                SelectPhase(groups.ContainsKey("recruit") ? "recruit" : groups.Keys.First());
            }
            void DrawState(int turn, int visibleSnapshots, int visibleCombat, StackPanel stage)
            {
                var turnDoc = docs[turn];
                if (visibleCombat > 0 && turnDoc?.Combat is { Count: > 0 } combatFrames)
                {
                    var combat = combatFrames[Math.Min(visibleCombat, combatFrames.Count) - 1];
                    stage.Children.Add(Fold($"交战快照   {visibleCombat} / {combatFrames.Count}", () =>
                    {
                        var sides = new StackPanel();
                        foreach (var side in combat.Players.OrderBy(p => p.Local || p.Teammate))
                            sides.Children.Add(Lineup(side, side.Teammate ? "队友" : side.Local
                                ? (g.Duos && !g.SeatAware ? "本方 · 归属未确认" : "我方") : "敌方", !side.Local && !side.Teammate, false));
                        return sides;
                    }));
                }
                var snapshots = turnDoc?.Snapshots;
                if (snapshots?.Count > 0 && visibleSnapshots > 0)
                {
                    var state = snapshots[Math.Clamp(visibleSnapshots - 1, 0, snapshots.Count - 1)];
                    stage.Children.Add(Section("招募状态"));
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
                        if (!string.IsNullOrWhiteSpace(effect.Text)) Fact(string.IsNullOrWhiteSpace(effect.Label) || effect.Label == effect.Id ? NameOf(effect.Id) : effect.Label, effect.Text);
                    stage.Children.Add(facts);
                    if (visibleSnapshots > 1)
                        stage.Children.Add(Fold($"状态变化  ·  {visibleSnapshots} 次", () =>
                        {
                            var history = new StackPanel();
                            foreach (var sample in snapshots.Take(visibleSnapshots))
                                history.Children.Add(Hint($"{sample.At}    金币 {sample.Gold}/{sample.MaxGold}    法强 {sample.SpellAttack}/{sample.SpellHealth}    宝石 {sample.GemAttack}/{sample.GemHealth}    元素 {sample.ElementalAttack}/{sample.ElementalHealth}    手牌 {sample.Hand?.Count ?? 0}"));
                            return history;
                        }));
                    if (state.Hand?.Count > 0)
                    {
                        stage.Children.Add(Hint("手牌"));
                        var hand = new WrapPanel { Margin = new Thickness(0, 5, 0, 6) };
                        foreach (var card in state.Hand)
                            hand.Children.Add(CardPicture(card.CardId, card.Cost > 0 ? card.Cost + "费" : null));
                        stage.Children.Add(hand);
                    }
                }
                var seen = g.Opponents?.FirstOrDefault(o => o.Turn == turn)?.Players;
                if (seen?.Count > 0)
                    stage.Children.Add(Fold($"可见对手  ·  {seen.Count} 人", () =>
                    {
                        var opponents = new StackPanel();
                        foreach (var opponent in seen)
                        {
                            var line = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
                            string name = !string.IsNullOrEmpty(opponent.Name) ? opponent.Name : NameOf(opponent.Hero);
                            line.Children.Add(Hint($"{name}    酒馆 {opponent.Tier}    三连 {opponent.Triples?.ToString() ?? "—"}    "));
                            if (!g.Spectator && CloudSync.SignedIn && !string.IsNullOrWhiteSpace(opponent.Name))
                                line.Children.Add(Chip("公开历史", false, () => LoadShared(opponent.Name)));
                            opponents.Children.Add(line);
                            if (opponent.Board?.Count > 0) opponents.Children.Add(Formation(opponent.Board, 58));
                        }
                        return opponents;
                    }));
            }
            SelectTurn(maxTurn);
            _roundRail.ScrollToBottom();
        }

        private FrameworkElement Formation(IEnumerable<BoardDoc> minions, double width = 68)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var list = minions.OrderBy(x => x.Position).ToList();
            if (!list.Any(x => x.Deity)) list = list.Take(7).ToList();
            else if (list.Count > 8) list = list.Take(8).ToList();
            foreach (var m in list)
            {
                var card = ResolveCard(m.CardId) ?? _panel.Art.ArtOnlyCard(m.CardId);
                var tile = new BoardTile(card, _panel.Art, width, m.Attack, m.Health,
                    m.Keywords ?? new List<string>(), m.Golden || m.CardId?.EndsWith("_G") == true, compact: true);
                tile.ToolTip = MinionTooltip(m, card);
                void Fetched(int id)
                {
                    if (card?.Id == id) tile.Dispatcher.BeginInvoke(new Action(() => { if (tile.IsLoaded) tile.Refresh(); }));
                }
                tile.Loaded += (_, _) => { _panel.Art.Fetched += Fetched; tile.Load(); };
                tile.Unloaded += (_, _) => { _panel.Art.Fetched -= Fetched; tile.Unload(); };
                row.Children.Add(tile);
            }
            return new Viewbox { Child = row, StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left };
        }

        private FrameworkElement MinionTooltip(BoardDoc minion, Card card)
        {
            var content = new StackPanel { MaxWidth = 310 };
            string title = card?.Name ?? NameOf(minion.CardId);
            if (minion.Golden || minion.CardId?.EndsWith("_G", StringComparison.Ordinal) == true)
                title = "金色-" + title;
            content.Children.Add(new TextBlock { Text = title, FontSize = 14,
                FontWeight = FontWeights.SemiBold, Foreground = Skin.Text,
                TextWrapping = TextWrapping.Wrap });
            content.Children.Add(new TextBlock { Text = $"{minion.Attack} / {minion.Health}",
                Margin = new Thickness(0, 3, 0, 0), FontSize = 12, FontWeight = FontWeights.Bold,
                Foreground = Skin.Text });

            var keywords = minion.Keywords?.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray();
            if (keywords?.Length > 0)
                content.Children.Add(TooltipLine("关键词", string.Join("、", keywords)));

            string rules = card?.CurrentRules(minion.Golden || minion.CardId?.EndsWith("_G", StringComparison.Ordinal) == true);
            if (!string.IsNullOrWhiteSpace(rules))
                content.Children.Add(TooltipLine("效果", rules));

            if (minion.Effects?.Count > 0)
            {
                content.Children.Add(new TextBlock { Text = "本局获得的效果", Margin = new Thickness(0, 7, 0, 2),
                    FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Skin.Text });
                foreach (var effect in minion.Effects)
                {
                    var effectName = !string.IsNullOrWhiteSpace(effect.CardId) ? NameOf(effect.CardId) : "属性变化";
                    var source = !string.IsNullOrWhiteSpace(effect.SourceCardId) ? NameOf(effect.SourceCardId) : null;
                    var details = new List<string>();
                    if (!string.IsNullOrWhiteSpace(source)) details.Add("来源：" + source);
                    if (effect.Attack != 0 || effect.Health != 0)
                        details.Add($"{(effect.Attack >= 0 ? "+" : "")}{effect.Attack} / {(effect.Health >= 0 ? "+" : "")}{effect.Health}");
                    content.Children.Add(TooltipLine(effectName, string.Join("  ·  ", details)));
                }
            }

            return new Border { Background = Skin.SurfaceRaised, BorderBrush = Skin.Line,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 8, 10, 8), Child = content };
        }

        private static FrameworkElement TooltipLine(string label, string value)
        {
            var line = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            line.Children.Add(new TextBlock { Text = label, FontSize = 10,
                Foreground = Skin.Muted, FontWeight = FontWeights.SemiBold });
            if (!string.IsNullOrWhiteSpace(value))
                line.Children.Add(new TextBlock { Text = value, FontSize = 11,
                    Foreground = Skin.Text, TextWrapping = TextWrapping.Wrap });
            return line;
        }

        private static FrameworkElement Fold(string title, Func<FrameworkElement> build)
        {
            var panel = new StackPanel();
            var label = new TextBlock { Text = "›   " + title, FontSize = 12, Foreground = Skin.Text,
                FontWeight = FontWeights.SemiBold };
            var header = new Border { Background = Skin.SurfaceRaised, Child = label,
                Padding = new Thickness(11, 8, 11, 8), CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand };
            panel.Children.Add(header);
            header.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (panel.Children.Count == 1)
                {
                    var body = build();
                    body.Margin = new Thickness(10, 4, 0, 5);
                    panel.Children.Add(body);
                    label.Text = "⌄   " + title;
                    label.Foreground = Skin.Accent;
                }
                else
                {
                    panel.Children.RemoveAt(1);
                    label.Text = "›   " + title;
                    label.Foreground = Skin.Text;
                }
            };
            panel.Margin = new Thickness(0, 2, 0, 3);
            return panel;
        }

        private static bool SystemTrigger(StepDoc step) => step.Action == "trigger" &&
            PlayRecorder.IsEngineTrigger(step.CardId ?? step.EffectCardId);

        // Keep the original event stream for scrubbing. Only adjacent activations of
        // the same entity/effect may share a row; their targets remain independent.
        private static List<(int Start, int Count)> Runs(List<StepDoc> events)
        {
            var runs = new List<(int, int)>();
            for (int start = 0; start < events.Count;)
            {
                var first = events[start];
                int end = start + 1;
                if (first.Action == "trigger" && first.Outcome == null && !IsGild(first) && (first.EntityId > 0 || !string.IsNullOrEmpty(first.CardId)))
                    while (end < events.Count && events[end] is { Action: "trigger" } next &&
                        next.At == first.At && next.Outcome == null && !IsGild(next) && next.PlayerId == first.PlayerId && next.EntityId == first.EntityId &&
                        next.CardId == first.CardId && next.EffectCardId == first.EffectCardId && next.Aura == first.Aura) end++;
                runs.Add((start, end - start));
                start = end;
            }
            return runs;
        }

        private FrameworkElement EventList(List<StepDoc> events, List<(int Start, int Count)> runs, int localId, bool timed = false)
        {
            return Page(runs.Count, index =>
            {
                var (start, count) = runs[index];
                var first = events[start];
                if (count == 1) return first.Linked != null ? LinkedRow(first, localId) : ActionRow(first, localId, timed);
                string owner = first.PlayerId > 0 && localId > 0 ? first.PlayerId == localId ? "我方" : "对方" : "";
                string time = timed ? "" : first.At;
                string bonus = first.Aura == null ? "" : "  ·  " + AuraName(first.Aura.Source) + "（推断） " +
                    AuraAmount(first.Aura with { Extra = first.Aura.Extra * count });
                return Fold($"{owner}  {NameOf(first.CardId ?? first.EffectCardId)}   ×{count}    {time}{bonus}",
                    () =>
                    {
                        var details = new StackPanel();
                        var id = first.CardId ?? first.EffectCardId;
                        string rules = ResolveCard(id)?.CurrentRules(id?.EndsWith("_G", StringComparison.Ordinal) == true);
                        if (!string.IsNullOrWhiteSpace(rules))
                            details.Children.Add(new TextBlock { Text = "当前卡面：" + rules, FontSize = 12, Foreground = Skin.Text,
                                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(7, 6, 0, 8) });
                        if (!events.GetRange(start, count).Any(s => s.TargetEntityId > 0))
                            details.Children.Add(Hint("日志未标明目标"));
                        details.Children.Add(Page(count, i => TriggerRow(events[start + i], localId, i + 1), last: false));
                        return details;
                    });
            }, last: false);
        }

        private FrameworkElement TriggerRow(StepDoc step, int localId, int number)
        {
            var row = new WrapPanel { Margin = new Thickness(7, 4, 0, 4) };
            row.Children.Add(Skin.Label($"第 {number} 次    ", 12, Skin.Accent));
            if (step.Aura != null) row.Children.Add(Skin.Label(AuraAmount(step.Aura) + "    ", 11, Skin.Accent));
            if (!string.IsNullOrEmpty(step.At)) row.Children.Add(Skin.Label(step.At + "    ", 11, Skin.Muted));
            if (!string.IsNullOrEmpty(step.EffectCardId) && step.EffectCardId != step.CardId)
                row.Children.Add(Skin.Label(NameOf(step.EffectCardId) + "    ", 12, Skin.Text));
            if (step.TargetEntityId > 0)
            {
                row.Children.Add(Skin.Label("→    ", 13, Skin.Muted));
                AddThumb(row, step.TargetCardId);
                row.Children.Add(Skin.Label(TargetName(step, localId), 12, Skin.Text));
            }
            return row;
        }

        private string TargetName(StepDoc step, int localId)
        {
            string target = !string.IsNullOrWhiteSpace(step.TargetCardId)
                ? NameOf(step.TargetCardId) + (step.Action == "trigger" ? " #" + step.TargetEntityId : "")
                : "实体 #" + step.TargetEntityId;
            if (step.TargetShop || step.Action == "gild" && step.Tag == "shop") return target + "（酒馆）";
            if (step.TargetPlayer > 0 && localId > 0)
                target += step.TargetPlayer == localId ? "（我方）" : "（对手）";
            return target;
        }

        private FrameworkElement Page(int count, Func<int, FrameworkElement> render, bool last)
        {
            const int size = 14;
            var box = new StackPanel();
            int pages = Math.Max(1, (count + size - 1) / size);
            void DrawPage(int page)
            {
                box.Children.Clear();
                if (pages > 1)
                {
                    var nav = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 6) };
                    if (page > 0) nav.Children.Add(Chip("‹ 前一页", false, () => DrawPage(page - 1)));
                    nav.Children.Add(new TextBlock { Text = $"{page + 1} / {pages}", Foreground = Skin.Muted,
                        Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
                    if (page + 1 < pages) nav.Children.Add(Chip("后一页 ›", false, () => DrawPage(page + 1)));
                    box.Children.Add(nav);
                }
                // Keep the most recent events together as the timeline advances.
                int offset = last ? pages * size - count : 0;
                for (int i = Math.Max(0, page * size - offset); i < Math.Min(count, (page + 1) * size - offset); i++)
                    box.Children.Add(render(i));
            }
            DrawPage(last ? pages - 1 : 0);
            return box;
        }

        private void LoadShared(string alias)
        {
            int request = ++_request;
            _status.Text = "正在查找 " + alias + " 的公开历史…";
            CloudSync.FetchPublicHistory(alias, (raw, error) =>
            {
                var games = ParseGames(raw);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (request != _request) return;
                    if (error != null) { _status.Text = error; return; }
                    if (_sharedAlias == null) _beforeShared = _games.Count == 0 ? null : _games;
                    _sharedAlias = alias;
                    _games = games;
                    Render();
                }));
            });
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

        private FrameworkElement ActionRow(StepDoc step, int localPlayerId, bool timed)
        {
            var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            string source = step.CardId ?? step.EffectCardId;
            if (step.Action == "triple" && step.NewValue > 0 && source?.StartsWith("TB_BaconUps_", StringComparison.Ordinal) == true &&
                _panel.Store.All.FirstOrDefault(card => card.Id == step.NewValue)?.ExternalId is { Length: > 0 } original)
                source = original + "_G";
            AddThumb(row, source);
            var description = new StackPanel { VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(7, 0, 10, 0) };
            description.Children.Add(new TextBlock { Text = step.Gilds?.Count > 0 ? ActionLabel(step.Action) + " · 点金" :
                step.Action == "cast" ? CastCredit(step, localPlayerId) + (step.Resolutions > 1 ? $" · 结算 {step.Resolutions} 次" : "") : step.Aura is { Kind: "battlecry" } battle
                    ? $"{ActionLabel(step.Action)} · 战吼 {battle.Base + battle.Extra} 次" : ActionLabel(step.Action),
                FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Skin.Accent });
            description.Children.Add(new TextBlock { Text = CardLabel(source, step.Action == "trigger" ? 0 : step.Cost),
                FontSize = 12, Foreground = Skin.Text, MaxWidth = 170, TextWrapping = TextWrapping.Wrap });
            if (!timed && !string.IsNullOrWhiteSpace(step.At))
                description.Children.Add(new TextBlock { Text = step.At,
                    FontSize = 9, Foreground = Skin.Muted });
            if (step.Linked == null && OutcomeText(step) is { Length: > 0 } outcome)
                description.Children.Add(new TextBlock { Text = outcome, FontSize = 11, Foreground = Skin.Gain,
                    MaxWidth = 330, TextWrapping = TextWrapping.Wrap });
            if (step.Shop != null)
                description.Children.Add(Skin.Label(step.Action == "shopBuff" ? ShopText(step.Shop) : "附魔值  " + Pair(step.Shop.Attack, step.Shop.Health), 11, Skin.Gain));
            if (step.Action == "change")
            {
                string previous = step.OldValue?.ToString() ?? "?";
                description.Children.Add(new TextBlock { Text = ObservedTagLabel(step.Tag) + "  "
                        + previous + " → " + step.NewValue,
                    FontSize = 11, Foreground = Skin.Accent });
            }
            else if (step.Action == "autoCast")
                description.Children.Add(new TextBlock { Text = CastCredit(step, localPlayerId), FontSize = 11,
                    Foreground = Skin.Text, MaxWidth = 225, TextWrapping = TextWrapping.Wrap });
            else if (step.Action != "cast" && step.Linked == null && step.PlayerId > 0 && localPlayerId > 0)
                description.Children.Add(new TextBlock { Text = step.PlayerId == localPlayerId ? "我方" : "对手",
                    FontSize = 10, Foreground = Skin.Muted });
            if (step.Action != "autoCast" && !string.IsNullOrWhiteSpace(step.EffectCardId) && step.EffectCardId != source)
                description.Children.Add(new TextBlock { Text = (step.Action == "death" ? "来源：" : "效果：") + NameOf(step.EffectCardId),
                    FontSize = 10, Foreground = Skin.Muted, MaxWidth = 170,
                    TextWrapping = TextWrapping.Wrap });
            row.Children.Add(description);
            if (step.TargetEntityId > 0 && (step.Action != "change" || step.EntityId != step.TargetEntityId) &&
                step.Gilds?.Any(x => x.TargetEntityId == step.TargetEntityId) != true) AddTarget(step);
            if (step.Gilds != null)
                foreach (var result in step.Gilds) AddTarget(result);
            if (step.OtherTargets != null)
                foreach (var additional in step.OtherTargets) AddTarget(additional);
            if (step.Action == "autoCast" && step.Spell is { } spell)
                row.Children.Add(new TextBlock { Text = SpellText(step), FontSize = 11, Foreground = Skin.Gain,
                    MaxWidth = 210, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            if (step.Aura is { } aura)
            {
                var credit = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(14, 0, 0, 0) };
                if (aura.Source != source) AddThumb(credit, AuraArt(aura.Source), false, 28);
                var detail = new StackPanel();
                detail.Children.Add(Skin.Label(aura.Source == source ? "加成来源（推断）" : AuraName(aura.Source) + "（推断）", 11, Skin.Muted));
                detail.Children.Add(Skin.Label(AuraAmount(aura), 12, Skin.Accent));
                credit.Children.Add(detail);
                row.Children.Add(credit);
            }
            void AddTarget(StepDoc aim)
            {
                var targetRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(targetRow);
                targetRow.Children.Add(new TextBlock { Text = "→", FontSize = 18,
                    Foreground = Skin.Muted, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 9, 0) });
                if (!string.IsNullOrWhiteSpace(aim.TargetCardId) && ResolveCard(aim.TargetCardId) != null)
                    AddThumb(targetRow, aim.TargetCardId);
                string target = TargetName(aim, step.Linked != null && aim.TargetPlayer == localPlayerId ? 0 : localPlayerId);
                targetRow.Children.Add(new TextBlock { Text = target,
                    FontSize = 11, Foreground = Skin.Text, VerticalAlignment = VerticalAlignment.Center,
                    MaxWidth = 155, TextWrapping = TextWrapping.Wrap });
            }
            return new Border { Child = row, Background = Skin.SurfaceRaised,
                CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 7, 9, 4),
                Margin = new Thickness(0, 0, 0, 7) };
        }

        private void AddThumb(Panel row, string id, bool allowArtOnly = false, double size = 36)
        {
            var card = ResolveCard(id) ?? (allowArtOnly ? _panel.Art.ArtOnlyCard(id) : null);
            if (card == null) return;
            var thumb = new ArtThumb(card, _panel.Art, size, oval: true) { BorderThickness = new Thickness(0),
                Background = Brushes.Transparent, Margin = new Thickness(0, 0, 5, 0) };
            void Fetched(int fetchedId)
            {
                if (fetchedId == card.Id) thumb.Dispatcher.BeginInvoke(new Action(() =>
                { if (thumb.IsLoaded) thumb.Refresh(); }));
            }
            thumb.Loaded += (_, _) => { _panel.Art.Fetched += Fetched; thumb.Load(); };
            thumb.Unloaded += (_, _) => { _panel.Art.Fetched -= Fetched; thumb.Unload(); };
            row.Children.Add(thumb);
        }

        private FrameworkElement CardPicture(string cardId, string detail, bool golden = false)
        {
            golden |= cardId?.EndsWith("_G", StringComparison.Ordinal) == true;
            var card = ResolveCard(cardId);
            if (card == null) return Hint(NameOf(cardId));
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
            if (externalId == "TB_BaconShop_3ofKindChecke") return "三连检查";
            if (externalId == "TB_BaconShop_8p_Reroll_Button") return "刷新酒馆";
            if (externalId == "TB_BaconShopLockAll_Button") return "冻结酒馆";
            if (externalId?.StartsWith("PET_", StringComparison.Ordinal) == true) return "宠物动画";
            if (externalId?.StartsWith("TB_BaconShop_8P_Player", StringComparison.Ordinal) == true) return "玩家效果";
            if (string.IsNullOrWhiteSpace(externalId) || externalId == "?") return "未知卡牌";
            bool golden = externalId.StartsWith("TB_BaconUps_", StringComparison.Ordinal) ||
                (externalId.EndsWith("_G", StringComparison.Ordinal) && !externalId.Contains("_SKIN_", StringComparison.Ordinal));
            var store = _panel?.Store;
            string name = externalId.StartsWith("BG_ShopBuff", StringComparison.Ordinal)
                ? store?.HistoryName(externalId + "_Ench") : null;
            name ??= store?.HistoryName(externalId);
            // The initial client sync may still be running when history is opened.
            name ??= externalId switch
            {
                "BG_ShopBuff_Elemental" or "BG_ShopBuff_Elemental_Ench" => "元素酒馆增益",
                "BG_ShopBuff_Ench" or "BG_ShopBuff_MultiRace_Ench" => "酒馆增益",
                "TB_BaconShop_DragBuy" => "购买随从",
                "TB_BaconShop_DragBuy_Spell" => "购买法术",
                "TB_BaconShop_DragSell" => "出售随从",
                _ => ResolveCard(externalId)?.Name
            };
            if (string.IsNullOrWhiteSpace(name) || name == externalId || name.Contains('_'))
            {
                // Some invisible enchantments have no name of their own (e.g.
                // BG37_312e4). Only use a source if its exact base ID resolves.
                int suffix = externalId.LastIndexOf('e');
                if (suffix > 0 && externalId.AsSpan(suffix + 1).IndexOfAnyExceptInRange('0', '9') < 0)
                {
                    string source = externalId[..suffix];
                    string origin = store?.HistoryName(source) ?? ResolveCard(source)?.Name;
                    if (!string.IsNullOrWhiteSpace(origin) && origin != source && !origin.Contains('_'))
                        return origin + " · 附魔";
                }
                return externalId.EndsWith("_Ench", StringComparison.Ordinal) ? "未识别的附魔" : "未识别的卡牌或效果";
            }
            return golden ? "金色-" + name : name;
        }

        private static string ActionLabel(string action) => action switch
        {
            "played" => "打出",
            "bought" => "购买",
            "sold" => "卖出",
            "cast" => "施放", "autoCast" => "自动施放", "shopBuff" => "酒馆增益",
            "resolution" => "法术结算",
            "aura" => "光环贡献", "gain" => "全局加成",
            "triple" => "三连", "gild" => "点金",
            "trigger" => "效果触发",
            "target" => "选定目标",
            "change" => "属性变化",
            "attack" => "攻击",
            "summon" => "召唤",
            "death" => "死亡",
            "left" => "离场 · 原因未记录",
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

        private static Border Chip(string text, bool active, Action click) => Skin.Choice(text, active, click);

        // ── 记录的形状（和 Game/PlayLog.cs 写出的 JSON 一一对应）──────────────────────────

        private sealed class GameDoc
        {
            [JsonIgnore] public string[] Files { get; set; }
            [JsonIgnore] public int? ActionCount { get; set; }
            [JsonPropertyName("startedAt")] public string StartedAt { get; set; }
            [JsonPropertyName("spectator")] public bool Spectator { get; set; }
            [JsonPropertyName("watchedName")] public string WatchedName { get; set; }
            [JsonPropertyName("hero")] public string Hero { get; set; }
            [JsonPropertyName("duos")] public bool Duos { get; set; }
            [JsonPropertyName("seatAware")] public bool SeatAware { get; set; }
            [JsonPropertyName("ratingBefore")] public int? RatingBefore { get; set; }
            [JsonPropertyName("ratingAfter")] public int? RatingAfter { get; set; }
            [JsonPropertyName("ratingChange")] public int? RatingChange { get; set; }
            [JsonIgnore] public HistoryRating Rating => HistoryRating.From(RatingBefore, RatingAfter, RatingChange);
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

        private class BoardDoc
        {
            public string CardId { get; set; }
            public int Attack { get; set; }
            public int Health { get; set; }
            public bool Golden { get; set; }
            public int Position { get; set; }
            public bool Deity { get; set; }
            public int? DeityProgress { get; set; }
            public List<string> Keywords { get; set; }
            public List<MinionEffectDoc> Effects { get; set; }
        }

        private sealed class MinionEffectDoc
        {
            public string CardId { get; set; }
            public string SourceCardId { get; set; }
            public int Attack { get; set; }
            public int Health { get; set; }
        }

        private sealed class TurnDoc
        {
            [JsonIgnore] public string ArchiveStart { get; set; }
            [JsonPropertyName("Turn")] public int Turn { get; set; }
            [JsonPropertyName("Steps")] public List<StepDoc> Steps { get; set; }
            [JsonPropertyName("Snapshots")] public List<TurnSnapshotDoc> Snapshots { get; set; }
            public string Result { get; set; }
            public int? CombatDamage { get; set; }
            public int OpponentSeat { get; set; }
            public List<CombatPlayerSnapshotDoc> Opening { get; set; }
            public List<CombatMinionSnapshotDoc> RecruitBoard { get; set; }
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
            public int HeroPower { get; set; }
            public bool Local { get; set; }
            public bool Teammate { get; set; }
            public List<string> OpeningEffects { get; set; }
            public List<string> TriggeredEffects { get; set; }
            public List<CombatMinionSnapshotDoc> Board { get; set; }
        }

        private sealed class CombatMinionSnapshotDoc : BoardDoc
        {
            public int EntityId { get; set; }
        }

        private sealed class StepDoc
        {
            [JsonPropertyName("Action")] public string Action { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Chain { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Node { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Parent { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int CastEntity { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SpellResult Spell { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public RecruitResult Outcome { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ShopValue Shop { get; set; }
            public string Phase { get; set; }
            [JsonPropertyName("CardId")] public string CardId { get; set; }
            [JsonPropertyName("Cost")] public int Cost { get; set; }
            // Some client versions wrote the collection type name instead of an effect ID.
            private string _effect;
            [JsonPropertyName("EffectCardId")] public string EffectCardId
            {
                get => _effect;
                set => _effect = string.IsNullOrEmpty(value) || value.StartsWith("System.Collections.", StringComparison.Ordinal) ? null : value;
            }
            [JsonPropertyName("EntityId")] public int EntityId { get; set; }
            [JsonPropertyName("PlayerId")] public int PlayerId { get; set; }
            [JsonPropertyName("TargetEntityId")] public int TargetEntityId { get; set; }
            [JsonPropertyName("TargetCardId")] public string TargetCardId { get; set; }
            [JsonPropertyName("TargetPlayer")] public int TargetPlayer { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool TargetShop { get; set; }
            [JsonIgnore] public string ControllerRole { get; set; }
            [JsonIgnore] public List<StepDoc> Linked { get; set; }
            [JsonIgnore] public StepDoc Root { get; set; }
            [JsonIgnore] public List<StepDoc> Gilds { get; set; }
            [JsonIgnore] public List<StepDoc> OtherTargets { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public AuraCredit Aura { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string RepeatSource { get; set; }
            [JsonIgnore] public int Resolutions { get; set; }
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
