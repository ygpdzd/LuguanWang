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

namespace LuguanWang.Ui.Codex
{
    /// <summary>
    /// 我的战绩：名次分布、英雄统计、最近对局，每局可点开按回合回放打牌卖牌的先后。
    /// 数据两个来源：本地 games/*.json（一直都在，断网也能看）；云端（绑了账号才能切，
    /// 拉的是自己名下的对局，跨机器）。统计只算终局记录。
    /// </summary>
    internal sealed class StatsWindow : Window
    {
        private static StatsWindow _open;

        public static void ShowFor(CodexPanel panel)
        {
            if (_open != null) { _open.Activate(); return; }
            _open = new StatsWindow(panel);
            _open.Show();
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

        private StatsWindow(CodexPanel panel)
        {
            _panel = panel;
            Title = "炉管王 · 我的战绩";
            Width = 620;
            Height = 720;
            MinWidth = 480;
            MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Skin.B(Color.FromRgb(0x14, 0x10, 0x0B));
            TextElement.SetFontFamily(this, Skin.Face);
            TextElement.SetForeground(this, Skin.Text);

            var root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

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
            Grid.SetRow(chips, 0);
            root.Children.Add(chips);

            Grid.SetRow(_status, 1);
            root.Children.Add(_status);

            var scroll = new ScrollViewer
            {
                Content = _body,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Margin = new Thickness(0, 4, 0, 0)
            };
            Grid.SetRow(scroll, 2);
            root.Children.Add(scroll);

            Content = root;
            Closed += (s, e) => _open = null;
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
            var games = new List<GameDoc>();
            try
            {
                if (Directory.Exists(GamesDir()))
                    foreach (string file in Directory.GetFiles(GamesDir(), "*.json"))
                    {
                        var g = TryParse(File.ReadAllText(file));
                        if (g != null) games.Add(g);
                    }
            }
            catch { /* 读不到就读不到了 */ }
            _games = Deduplicate(SortDesc(games));
            Render();
        }

        private void LoadCloud()
        {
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
                    // A finished Battlegrounds match cannot normally have only the two setup
                    // rounds used by the old recorder self-check. Ignore those stale probe files.
                    && g.Turns != null && g.Turns.Count >= 3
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
            g.Hero ?? "", g.Duos ? "1" : "0", g.Place, g.Tier,
            JsonSerializer.Serialize(g.Turns ?? new List<TurnDoc>()));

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
            if (_games.Count == 0) { RenderEmpty(); return; }

            var finals = _games.Where(g => g.Place > 0).ToList();
            int games = finals.Count;
            double avgPlace = games > 0 ? finals.Average(g => g.Place) : 0;
            int wins = finals.Count(g => g.Place == 1);
            double avgTurns = games > 0 ? finals.Average(g => g.Turns?.Count ?? 0) : 0;
            _status.Text = string.Format(CultureInfo.InvariantCulture,
                "{0} 局 · 平均名次 {1:F2} · 吃鸡 {2} · 平均回合 {3:F1}", games, avgPlace, wins, avgTurns);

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

        private void RenderEmpty()
        {
            _body.Children.Add(Hint(_source == 0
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
                Background = Skin.Alpha(Skin.Gold, (byte)(place == 1 ? 0xC0 : 0x50)),
                CornerRadius = new CornerRadius(3),
                Height = 14,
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
            var row = new Border
            {
                Background = Skin.Alpha(Skin.Gold, 0x14),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = (g.StartedAt ?? "").PadRight(0) + "  " + NameOf(g.Hero)
                        + (g.Duos ? "（双打）" : "") + " · 第" + g.Place + "名 · " + (g.Turns?.Count ?? 0)
                        + "回合 · " + actions + "动作",
                    FontSize = 12,
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            };
            row.MouseLeftButtonUp += (s, e) => { e.Handled = true; ShowDetail(g); };
            row.MouseEnter += (s, e) => row.Background = Skin.Alpha(Skin.Gold, 0x33);
            row.MouseLeave += (s, e) => row.Background = Skin.Alpha(Skin.Gold, 0x14);
            return row;
        }

        /// <summary>One game, turn by turn, in the order things happened.</summary>
        private void ShowDetail(GameDoc g)
        {
            _body.Children.Clear();
            var back = Chip("← 返回", false, Render);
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

            if (g.Turns == null || g.Turns.Count == 0)
            {
                _body.Children.Add(Hint("这局没有记录到动作。"));
                return;
            }
            foreach (var t in g.Turns.OrderBy(t => t.Turn))
            {
                var block = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
                block.Children.Add(new TextBlock
                {
                    Text = "第" + t.Turn + "回合",
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Skin.Muted
                });
                if (t.Steps != null && t.Steps.Count > 0)
                {
                    foreach (var s in t.Steps)
                        block.Children.Add(new TextBlock
                        {
                            Text = "　· " + ActionLabel(s.Action) + " " + CardLabel(s.CardId, s.Cost),
                            FontSize = 12,
                            Foreground = Skin.Text,
                            TextTrimming = TextTrimming.CharacterEllipsis
                        });
                }
                else
                {
                    // 老记录没有 Steps：按组回放，组内仍是有序的
                    var parts = new List<string>();
                    if (t.Played?.Count > 0)
                        parts.Add("打出 " + string.Join("、", t.Played.Select(c => CardLabel(c.CardId, c.Cost))));
                    if (t.Sold?.Count > 0)
                        parts.Add("卖出 " + string.Join("、", t.Sold.Select(c => CardLabel(c.CardId, c.Cost))));
                    if (t.Cast?.Count > 0)
                        parts.Add("施放 " + string.Join("、", t.Cast.Select(c => CardLabel(c.CardId, c.Cost))));
                    if (t.Golden?.Count > 0)
                        parts.Add("金化 " + string.Join("、", t.Golden.Select(c => CardLabel(c.CardId, c.Cost))));
                    block.Children.Add(new TextBlock
                    {
                        Text = parts.Count > 0 ? "　· " + string.Join("；", parts) : "　· 无动作",
                        FontSize = 12,
                        Foreground = Skin.Text,
                        TextWrapping = TextWrapping.Wrap
                    });
                }
                _body.Children.Add(block);
            }
            _body.Children.Add(Hint("记录来自日志事件流，组间顺序精确；更早的版本只有按动作分组的记录。"));
        }

        // ── 名字 ────────────────────────────────────────────────────────────────────────

        private string NameOf(string externalId) =>
            _panel?.Store?.ByExternalId(externalId)?.Name ?? externalId ?? "?";

        private static string ActionLabel(string action) => action switch
        {
            "played" => "打出",
            "sold" => "卖出",
            "cast" => "施放",
            "golden" => "金化",
            _ => action ?? "?"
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
                Background = Skin.Alpha(Skin.Gold, active ? (byte)0x66 : (byte)0x1A),
                BorderBrush = Skin.Alpha(Skin.Gold, active ? (byte)0xC0 : (byte)0x50),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(14, 5, 14, 5),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 12,
                    Foreground = active ? Skin.B(Skin.GoldHot) : Skin.Text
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
            [JsonPropertyName("place")] public int Place { get; set; }
            [JsonPropertyName("tier")] public int Tier { get; set; }
            [JsonPropertyName("final")] public bool Final { get; set; }
            [JsonPropertyName("turns")] public List<TurnDoc> Turns { get; set; }
        }

        private sealed class TurnDoc
        {
            [JsonPropertyName("Turn")] public int Turn { get; set; }
            [JsonPropertyName("Steps")] public List<StepDoc> Steps { get; set; }
            [JsonPropertyName("Played")] public List<CardRef> Played { get; set; }
            [JsonPropertyName("Sold")] public List<CardRef> Sold { get; set; }
            [JsonPropertyName("Cast")] public List<CardRef> Cast { get; set; }
            [JsonPropertyName("Golden")] public List<CardRef> Golden { get; set; }
        }

        private sealed class StepDoc
        {
            [JsonPropertyName("Action")] public string Action { get; set; }
            [JsonPropertyName("CardId")] public string CardId { get; set; }
            [JsonPropertyName("Cost")] public int Cost { get; set; }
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
            chip.Background = Skin.Alpha(Skin.Gold, active ? (byte)0x66 : (byte)0x1A);
            chip.BorderBrush = Skin.Alpha(Skin.Gold, active ? (byte)0xC0 : (byte)0x50);
            if (chip.Child is TextBlock t)
                t.Foreground = active ? Skin.B(Skin.GoldHot) : Skin.Text;
        }
    }
}
