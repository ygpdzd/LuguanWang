using System;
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
    /// Control center with overview, codex and account pages. Changes apply immediately and
    /// persist; the singleton keeps tray clicks on the same window.
    /// </summary>
    internal sealed class SettingsWindow : Window
    {
        private static SettingsWindow _open;
        private readonly CodexPanel _panel;
        private string _page = "overview";
        private CodexPanel _codexView;
        private string _publicStatus;

        public static void ShowFor(CodexPanel panel, string page = "overview")
        {
            if (_open != null) { _open._page = page; _open.BuildContent(); _open.Activate(); return; }
            _open = new SettingsWindow(panel);
            _open._page = page;
            _open.BuildContent();
            _open.Show();
        }

        internal static void SmokeTest(CodexPanel panel)
        {
            var view = new SettingsWindow(panel);
            foreach (string page in new[] { "overview", "codex", "history", "settings", "account" })
            {
                view._page = page;
                view.BuildContent();
                if (view.Content is not FrameworkElement content)
                    throw new InvalidOperationException("控制中心未能创建页面：" + page);
                content.Measure(new Size(1050, 740));
                content.Arrange(new Rect(0, 0, 1050, 740));
                content.UpdateLayout();
            }
            view._codexView?.Dispose();
            view.Content = null;
        }

        private SettingsWindow(CodexPanel panel)
        {
            _panel = panel;
            Title = "炉管王 · 控制中心";
            ShowInTaskbar = false;
            Width = 1050;
            Height = 740;
            MinWidth = 790;
            MinHeight = 500;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.CanResize;
            Background = Skin.Canvas;
            TextElement.SetFontFamily(this, Skin.Face);
            TextElement.SetForeground(this, Skin.Text);

            Closed += (s, e) => { _codexView?.Dispose(); _open = null; };
            BuildContent();
        }

        /// <summary>Rebuilt after every choice: the chips carry their own active state.</summary>
        private void BuildContent()
        {
            _codexView?.Dispose();
            _codexView = null;
            var root = new Grid { Background = Skin.Canvas };
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(188) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var sidebar = new StackPanel { Margin = new Thickness(16, 22, 16, 16) };
            sidebar.Children.Add(new TextBlock
            {
                Text = "炉管王", FontSize = 19, FontWeight = FontWeights.SemiBold,
                Foreground = Skin.Text, Margin = new Thickness(8, 0, 0, 24)
            });
            sidebar.Children.Add(Nav("⌂", "总览", "overview"));
            sidebar.Children.Add(Nav("▦", "图鉴", "codex"));
            sidebar.Children.Add(Nav("▤", "历史战绩", "history"));
            sidebar.Children.Add(Nav("⚙", "设置", "settings"));
            sidebar.Children.Add(Nav("◉", "账号", "account"));
            var side = new Border { Background = Skin.Surface, Child = sidebar };
            root.Children.Add(side);

            var rows = new StackPanel { Margin = new Thickness(32, 28, 32, 28) };
            string title = _page == "settings" ? "图鉴显示" : _page == "account" ? "账号与同步" : "控制中心";
            string subtitle = _page == "settings" ? "调整卡牌浏览方式" : _page == "account"
                ? "管理数据共建与账号" : "快速进入你常用的功能";
            rows.Children.Add(new TextBlock { Text = title, FontSize = 23,
                FontWeight = FontWeights.SemiBold, Foreground = Skin.Text });
            rows.Children.Add(new TextBlock
            {
                Text = subtitle, FontSize = 12, Foreground = Skin.Muted,
                Margin = new Thickness(0, 5, 0, 23)
            });

            if (_page == "overview")
            {
                rows.Children.Add(ActionCard("打开图鉴", "查找随从、法术和英雄", "▦",
                    () => { _page = "codex"; BuildContent(); }));
                rows.Children.Add(ActionCard("历史战绩", "查看名次、英雄表现和回合记录", "▤",
                    () => { _page = "history"; BuildContent(); }));
                rows.Children.Add(ActionCard("图鉴设置", "视图、预览和筛选顺序", "⚙",
                    () => { _page = "settings"; BuildContent(); }));
                rows.Children.Add(new TextBlock { Text = "数据共建 · " + CloudSync.StatusText,
                    FontSize = 11, Foreground = Skin.Muted, Margin = new Thickness(2, 15, 0, 0) });
            }
            else if (_page == "settings")
            {
                rows.Children.Add(SectionTitle("浏览"));
                rows.Children.Add(Row("视图", "列表", "卡片",
                    _panel.View == "list", _panel.View == "card",
                    list => _panel.ApplyView(list ? "list" : "card")));
                rows.Children.Add(Row("悬停预览", "开", "关",
                    CodexSettings.Preview, !CodexSettings.Preview,
                    on => _panel.ApplyPreview(on)));
                rows.Children.Add(ChoicesRow("预览宽度", HoverSizes(),
                    CodexSettings.HoverWidth, value => _panel.ApplyHoverWidth(value)));
                rows.Children.Add(SectionTitle("独立图鉴卡牌大小"));
                rows.Children.Add(ChoicesRow("宽度", CardSizes(),
                    CodexSettings.CardWidth, value => _panel.ApplyCardWidth(value)));
                rows.Children.Add(SectionTitle("筛选"));
                rows.Children.Add(OrderRow());
            }
            else if (_page == "account")
            {
                rows.Children.Add(CloudRow());
                if (!CloudSync.SignedIn)
                    rows.Children.Add(CloudLoginWindow.CreateEmbedded(BuildContent));
                else
                    rows.Children.Add(PublicHistoryRow());
            }

            var content = new ScrollViewer { Content = rows,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Grid.SetColumn(content, 1);
            root.Children.Add(content);
            if (_page == "history")
            {
                root.Children.Remove(content);
                var history = StatsWindow.CreateEmbedded(_panel);
                Grid.SetColumn(history, 1);
                root.Children.Add(history);
            }
            else if (_page == "codex")
            {
                root.Children.Remove(content);
                _codexView = new CodexPanel(_panel.Store, _panel.Art, watchMatch: false);
                _codexView.FeedMatch(_panel.CurrentMatch);
                Grid.SetColumn(_codexView, 1);
                root.Children.Add(_codexView);
            }
            Content = root;
        }

        private FrameworkElement Nav(string icon, string label, string page)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new TextBlock { Text = icon, Width = 27, FontSize = 16,
                Foreground = page == _page ? Skin.Accent : Skin.Muted });
            line.Children.Add(new TextBlock { Text = label, FontSize = 13,
                Foreground = page == _page ? Skin.Text : Skin.Muted,
                VerticalAlignment = VerticalAlignment.Center });
            var item = new Border { Background = page == _page ? Skin.SurfaceRaised : Brushes.Transparent,
                CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 10, 10),
                Margin = new Thickness(0, 0, 0, 4), Cursor = Cursors.Hand, Child = line };
            item.MouseLeftButtonUp += (s, e) => { e.Handled = true; _page = page; BuildContent(); };
            return item;
        }

        private FrameworkElement ActionCard(string title, string description, string icon, Action click)
        {
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(43) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var mark = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(9),
                Background = Skin.SurfaceRaised, Child = new TextBlock { Text = icon, FontSize = 16,
                    Foreground = Skin.Accent, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center } };
            line.Children.Add(mark);
            var copy = new StackPanel();
            copy.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold,
                Foreground = Skin.Text });
            copy.Children.Add(new TextBlock { Text = description, FontSize = 11,
                Foreground = Skin.Muted, Margin = new Thickness(0, 3, 0, 0) });
            Grid.SetColumn(copy, 1); line.Children.Add(copy);
            var arrow = new TextBlock { Text = "›", FontSize = 24, Foreground = Skin.Muted,
                VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(arrow, 2); line.Children.Add(arrow);
            var card = new Border { Background = Skin.Surface, CornerRadius = new CornerRadius(10),
                Padding = new Thickness(15), Margin = new Thickness(0, 0, 0, 10),
                Cursor = Cursors.Hand, Child = line };
            card.MouseEnter += (s, e) => card.Background = Skin.SurfaceRaised;
            card.MouseLeave += (s, e) => card.Background = Skin.Surface;
            card.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); };
            return card;
        }

        private static FrameworkElement SectionTitle(string text) => new Border
        {
            BorderBrush = Skin.LineSoft,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 0, 0, 9),
            Margin = new Thickness(0, 20, 0, 1),
            Child = new TextBlock { Text = text, FontSize = 12,
                FontWeight = FontWeights.SemiBold, Foreground = Skin.Text }
        };

        /// <summary>数据共建：一个开关 + 一行账号状态。开而未登录就弹绑定窗口。</summary>
        private FrameworkElement CloudRow()
        {
            var row = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            row.Children.Add(new TextBlock
            {
                Text = "数据共建",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = Skin.Text,
                Margin = new Thickness(0, 0, 0, 7)
            });
            row.Children.Add(new TextBlock
            {
                Text = CloudSync.StatusText,
                FontSize = 11,
                Foreground = Skin.Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            });
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(Chip("开", CodexSettings.ShareData, () => PickShare(true)));
            var off = Chip("关", !CodexSettings.ShareData, () => PickShare(false));
            off.Margin = new Thickness(6, 0, 12, 0);
            line.Children.Add(off);
            if (!CloudSync.SignedIn)
            {
                var bind = Chip("绑定账号", false, () => { _page = "account"; BuildContent(); });
                bind.Margin = new Thickness(12, 0, 0, 0);
                line.Children.Add(bind);
            }
            else
            {
                var outChip = Chip("退出", false, () => { CloudSync.SignOut(); BuildContent(); });
                outChip.Margin = new Thickness(12, 0, 0, 0);
                line.Children.Add(outChip);
            }
            row.Children.Add(line);
            return row;
        }

        private void PickShare(bool on)
        {
            CodexSettings.ShareData = on;
            CloudSync.Enabled = on;
            if (!on && CodexSettings.ShareHistory)
            {
                CodexSettings.ShareHistory = false;
                CodexSettings.PublicSyncPending = true;
                _publicStatus = "正在撤销云端公开记录…";
                if (CloudSync.SignedIn)
                    CloudSync.SyncPublicHistory(error => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _publicStatus = error ?? "公开记录已撤销";
                        BuildContent();
                    })));
            }
            CodexSettings.Save();
            if (on && !CloudSync.SignedIn) _page = "account";
            BuildContent();
        }

        private FrameworkElement PublicHistoryRow()
        {
            var row = new StackPanel { Margin = new Thickness(0, 22, 0, 0) };
            row.Children.Add(SectionTitle("共享我的历史战绩"));
            row.Children.Add(new TextBlock
            {
                Text = "仅在你明确开启后，其他已登录用户才能按公开昵称查看你的已结束对局。公开内容不含本局其他玩家姓名和战队。昵称需与你在对局中显示的一致；同名玩家可能无法区分。",
                FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = Skin.Muted,
                Margin = new Thickness(0, 8, 0, 10)
            });
            var alias = new TextBox { Text = CodexSettings.PublicAlias, MaxLength = 40,
                Padding = new Thickness(8, 6, 8, 6), Background = Skin.SurfaceRaised,
                Foreground = Skin.Text, BorderBrush = Skin.LineSoft };
            row.Children.Add(alias);
            var status = new TextBlock { Text = _publicStatus, Foreground = Skin.Muted, FontSize = 11,
                Margin = new Thickness(0, 7, 0, 0), TextWrapping = TextWrapping.Wrap };
            var actions = new StackPanel { Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 10, 0, 0) };
            actions.Children.Add(Chip("公开", CodexSettings.ShareHistory, () => ChangePublic(true)));
            var off = Chip("撤销公开", !CodexSettings.ShareHistory, () => ChangePublic(false));
            off.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(off);
            row.Children.Add(actions);
            row.Children.Add(status);
            return row;

            void ChangePublic(bool on)
            {
                string name = alias.Text.Trim();
                if (on && (!CodexSettings.ShareData || name.Length < 2))
                { status.Text = "请先开启数据共建，并填写至少 2 个字符的公开昵称"; return; }
                CodexSettings.PublicAlias = name;
                CodexSettings.ShareHistory = on;
                CodexSettings.PublicSyncPending = true;
                CodexSettings.Save();
                _publicStatus = on ? "正在上传已结束的对局…" : "正在撤销云端公开记录…";
                status.Text = _publicStatus;
                CloudSync.SyncPublicHistory(error => Dispatcher.BeginInvoke(new Action(() =>
                {
                    _publicStatus = error ?? (on ? "公开历史已同步" : "公开记录已撤销");
                    BuildContent();
                })));
            }
        }

        private static (string text, int value)[] CardSizes() =>
            new[] { ("120", 120), ("140", 140), ("160", 160), ("180", 180), ("200", 200) };
        private static (string text, int value)[] HoverSizes() =>
            new[] { ("200", 200), ("230", 230), ("260", 260), ("300", 300), ("340", 340) };

        /// <summary>The filter strip's order, as six chips — one per permutation of 关键词 /
        /// 种族 / 回合. Short words, separated by dots, so all six wrap into two tidy lines.</summary>
        private FrameworkElement OrderRow()
        {
            (string text, string value)[] options =
            {
                ("词·族·回合", "keyword,tribe,turn"),
                ("族·词·回合", "tribe,keyword,turn"),
                ("词·回合·族", "keyword,turn,tribe"),
                ("族·回合·词", "tribe,turn,keyword"),
                ("回合·词·族", "turn,keyword,tribe"),
                ("回合·族·词", "turn,tribe,keyword")
            };
            var row = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            row.Children.Add(new TextBlock
            {
                Text = "筛选顺序",
                FontSize = 11,
                Foreground = Skin.Muted,
                Margin = new Thickness(0, 0, 12, 6)
            });
            var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var (text, value) in options)
            {
                var chip = Chip(text, value == CodexSettings.FilterOrder, () => _panel.ApplyFilterOrder(value));
                chip.Margin = new Thickness(0, 0, 6, 6);
                wrap.Children.Add(chip);
            }
            row.Children.Add(wrap);
            return row;
        }

        private FrameworkElement Row(string label, string aText, string bText,
            bool aActive, bool bActive, Action<bool> pick)        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            row.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11,
                Foreground = Skin.Muted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            });
            row.Children.Add(Chip(aText, aActive, () => pick(true)));
            var b = Chip(bText, bActive, () => pick(false));
            b.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(b);
            return row;
        }

        /// <summary>One labelled row of N chips. `pick` receives the
        /// chosen value; the rebuild re-lights the active one.</summary>
        private FrameworkElement ChoicesRow(string label, (string text, int value)[] options,
            int current, Action<int> pick)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            row.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11,
                Foreground = Skin.Muted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            });
            for (int i = 0; i < options.Length; i++)
            {
                var (text, value) = options[i];
                var chip = Chip(text, value == current, () => pick(value));
                if (i > 0) chip.Margin = new Thickness(6, 0, 0, 0);
                row.Children.Add(chip);
            }
            return row;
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
            chip.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); BuildContent(); };
            return chip;
        }
    }
}
