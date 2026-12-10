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
    /// The settings in a small window of their own. The compact strip's ⚙ opens this instead of a
    /// sheet laid over the panel — the overlay window's hit routing kept swallowing that sheet's
    /// clicks, and a floating layer over a floating window reads as two things anyway. A choice
    /// writes through to the settings file and applies to the panel live; the window is a
    /// singleton, so a second ⚙ just raises the one already open.
    /// </summary>
    internal sealed class SettingsWindow : Window
    {
        private static SettingsWindow _open;
        private readonly CodexPanel _panel;

        public static void ShowFor(CodexPanel panel)
        {
            if (_open != null) { _open.Activate(); return; }
            _open = new SettingsWindow(panel);
            _open.Show();
        }

        private SettingsWindow(CodexPanel panel)
        {
            _panel = panel;
            Title = "炉管王 · 控制中心";
            Width = 330;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.ToolWindow;
            Background = Skin.B(Color.FromRgb(0x14, 0x10, 0x0B));
            TextElement.SetFontFamily(this, Skin.Face);
            TextElement.SetForeground(this, Skin.Text);

            Closed += (s, e) => _open = null;
            BuildContent();
        }

        /// <summary>Rebuilt after every choice: the chips carry their own active state.</summary>
        private void BuildContent()
        {
            var rows = new StackPanel { Margin = new Thickness(16) };
            rows.Children.Add(new TextBlock
            {
                Text = "控制中心",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold
            });
            var links = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            links.Children.Add(Chip("历史战绩", false, () => StatsWindow.ShowFor(_panel)));
            var codex = Chip("打开图鉴", false, () => _panel.OpenStandalone());
            codex.Margin = new Thickness(8, 0, 0, 0);
            links.Children.Add(codex);
            rows.Children.Add(links);
            rows.Children.Add(Row("视图", "列表", "卡片",
                _panel.View == "list", _panel.View == "card",
                list => _panel.ApplyView(list ? "list" : "card")));
            rows.Children.Add(Row("悬停预览", "开", "关",
                CodexSettings.Preview, !CodexSettings.Preview,
                on => _panel.ApplyPreview(on)));
            // One count per wall: the minion gallery and the spell faces are read at different
            // sizes, so a single number cannot serve both.
            rows.Children.Add(ChoicesRow("随从每行", PerRow(),
                CodexSettings.ColumnsMinion, value => _panel.ApplyColumns(value, CodexSettings.ColumnsSpell)));
            rows.Children.Add(ChoicesRow("法术每行", PerRow(),
                CodexSettings.ColumnsSpell, value => _panel.ApplyColumns(CodexSettings.ColumnsMinion, value)));
            rows.Children.Add(OrderRow());
            rows.Children.Add(new TextBlock
            {
                Text = "账号管理",
                FontSize = 11,
                Foreground = Skin.Muted,
                Margin = new Thickness(0, 14, 0, 6)
            });
            rows.Children.Add(CloudRow());
            Content = rows;
        }

        /// <summary>数据共建：一个开关 + 一行账号状态。开而未登录就弹绑定窗口。</summary>
        private FrameworkElement CloudRow()
        {
            var row = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            row.Children.Add(new TextBlock
            {
                Text = "数据共建",
                FontSize = 11,
                Foreground = Skin.Muted,
                Margin = new Thickness(0, 0, 12, 6)
            });
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(Chip("开", CodexSettings.ShareData, () => PickShare(true)));
            var off = Chip("关", !CodexSettings.ShareData, () => PickShare(false));
            off.Margin = new Thickness(6, 0, 12, 0);
            line.Children.Add(off);
            line.Children.Add(new TextBlock
            {
                Text = CloudSync.StatusText,
                FontSize = 11,
                Foreground = Skin.Muted,
                VerticalAlignment = VerticalAlignment.Center
            });
            if (!CloudSync.SignedIn)
            {
                var bind = Chip("绑定账号", false, () => CloudLoginWindow.ShowFor(BuildContent));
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
            CodexSettings.Save();
            if (on && !CloudSync.SignedIn) CloudLoginWindow.ShowFor(BuildContent);
            BuildContent();
        }

        private static (string text, int value)[] PerRow() =>
            new[] { ("自动", 0), ("3", 3), ("4", 4), ("5", 5), ("6", 6) };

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

        /// <summary>One labelled row of N chips — 每行几个's 自动/3/4/5/6. `pick` receives the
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
            chip.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); BuildContent(); };
            return chip;
        }
    }
}
