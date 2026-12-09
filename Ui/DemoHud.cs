using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TantrumsOverlay.Ui
{
    /// <summary>
    /// A demonstration board: four opponents, the turn, the tavern tier. The numbers are invented —
    /// what it is here to prove is the surface, not the data. It shows the four things every real
    /// panel will need: a measured panel that grows with its text, a hairline rule, a row of pills,
    /// and a list whose rows align on a column without a fixed pixel grid.
    ///
    /// Note what is *not* here: no scale factor. Sizes are in DIPs and WPF already maps those to the
    /// monitor's DPI (the manifest asks for PerMonitorV2), so 12pt is 12pt at 100% and at 150%. The
    /// old toolkit threaded a hand-computed scale through every measurement; that is a permanent tax
    /// on every new control and it is why the same panel looked different on two machines.
    /// </summary>
    internal sealed class DemoHud : Grid
    {
        private sealed class Opponent
        {
            public string Name;
            public string Mmr;
            public int Tier;
            public bool Alive;
            public string Initial;
        }

        private readonly List<Opponent> _opponents = new List<Opponent>
        {
            new Opponent { Name = "拉卡尼休", Mmr = "5,120", Tier = 4, Alive = true, Initial = "拉" },
            new Opponent { Name = "雷诺·杰克逊", Mmr = "4,880", Tier = 3, Alive = true, Initial = "雷" },
            new Opponent { Name = "巫妖王", Mmr = "6,040", Tier = 5, Alive = true, Initial = "巫" },
            new Opponent { Name = "伊莉斯·逐星", Mmr = "4,310", Tier = 2, Alive = false, Initial = "伊" }
        };

        public DemoHud()
        {
            Background = Brushes.Transparent;

            // FontFamily and Foreground are attached properties (TextElement), not properties of a
            // Panel — setting them here is what makes every nested TextBlock inherit the typeface
            // without a style or a per-element assignment.
            TextElement.SetFontFamily(this, Skin.Face);
            TextElement.SetForeground(this, Skin.Text);

            Children.Add(BuildStatus());
            Children.Add(BuildOpponents());
            Children.Add(BuildHint());
        }

        // ---------------------------------------------------------------- turn / tier

        private FrameworkElement BuildStatus()
        {
            var stack = new StackPanel();
            stack.Children.Add(Skin.Label("酒馆战棋 · 示例", 9.5));
            stack.Children.Add(new Border { Height = 6 });
            stack.Children.Add(Skin.Title("第 8 回合", 19));

            var chips = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
            chips.Children.Add(Pill("等级", "4"));
            chips.Children.Add(Pill("金币", "9"));
            chips.Children.Add(Pill("铜", "6,412"));
            stack.Children.Add(chips);

            var panel = Skin.Panel(stack);
            panel.HorizontalAlignment = HorizontalAlignment.Left;
            panel.VerticalAlignment = VerticalAlignment.Top;
            panel.Margin = new Thickness(18, 16, 0, 0);
            return panel;
        }

        private static Border Pill(string key, string value)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(Skin.Label(key, 9.5));
            row.Children.Add(new Border { Width = 5 });
            row.Children.Add(new TextBlock
            {
                Text = value,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = Skin.Accent,
                VerticalAlignment = VerticalAlignment.Center
            });

            return new Border
            {
                Background = Skin.B(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
                BorderBrush = Skin.LineSoft,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(9, 3, 9, 3),
                Margin = new Thickness(0, 0, 5, 0),
                Child = row
            };
        }

        // ---------------------------------------------------------------- opponents

        private FrameworkElement BuildOpponents()
        {
            var stack = new StackPanel();

            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var title = Skin.Label("对手", 10, Skin.B(Skin.Gold));
            var count = Skin.Label(_opponents.Count + " 家", 9.5);
            Grid.SetColumn(count, 1);
            header.Children.Add(title);
            header.Children.Add(count);
            stack.Children.Add(header);

            for (int i = 0; i < _opponents.Count; i++)
            {
                if (i == 0) stack.Children.Add(new Border { Height = 3 });
                stack.Children.Add(new Border { Height = 1, Background = Skin.LineSoft, Margin = new Thickness(0, 7, 0, 7) });
                stack.Children.Add(BuildRow(_opponents[i]));
            }

            var panel = Skin.Panel(stack, 12, 11);
            panel.HorizontalAlignment = HorizontalAlignment.Right;
            panel.VerticalAlignment = VerticalAlignment.Top;
            panel.Margin = new Thickness(0, 16, 18, 0);
            panel.Width = 312;
            return panel;
        }

        private FrameworkElement BuildRow(Opponent opponent)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var avatar = new Grid { Width = 29, Height = 29, Margin = new Thickness(0, 0, 10, 0) };
            avatar.Children.Add(new Ellipse
            {
                Fill = Skin.Alpha(Skin.Gold, 0x26),
                Stroke = Skin.Alpha(Skin.Gold, opponent.Alive ? (byte)0x66 : (byte)0x2A),
                StrokeThickness = 1
            });
            avatar.Children.Add(new TextBlock
            {
                Text = opponent.Initial,
                FontSize = 12,
                Foreground = opponent.Alive ? Skin.Text : Skin.Muted,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            row.Children.Add(avatar);

            var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            name.Children.Add(new TextBlock
            {
                Text = opponent.Name,
                FontSize = 14,
                Foreground = opponent.Alive ? Skin.Text : Skin.Muted
            });
            name.Children.Add(new TextBlock
            {
                Text = opponent.Mmr + " MMR",
                FontSize = 10.5,
                Foreground = Skin.Muted
            });
            Grid.SetColumn(name, 1);
            row.Children.Add(name);

            var right = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            right.Children.Add(new TextBlock
            {
                Text = "T" + opponent.Tier,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = opponent.Alive ? Skin.Accent : Skin.Muted,
                HorizontalAlignment = HorizontalAlignment.Right
            });
            right.Children.Add(new TextBlock
            {
                Text = opponent.Alive ? "存活" : "淘汰",
                FontSize = 10,
                Foreground = opponent.Alive ? Skin.Muted : Skin.B(Color.FromRgb(0x7C, 0x73, 0x64)),
                HorizontalAlignment = HorizontalAlignment.Right
            });
            Grid.SetColumn(right, 2);
            row.Children.Add(right);

            return row;
        }

        // ---------------------------------------------------------------- hint

        private FrameworkElement BuildHint()
        {
            var text = new TextBlock
            {
                Text = "F3 面板  ·  F4 交互  ·  F8 隐藏",
                FontSize = 9.5,
                Foreground = Skin.Muted
            };

            var pill = new Border
            {
                Background = Skin.B(Color.FromArgb(0xB8, 0x0B, 0x09, 0x06)),
                BorderBrush = Skin.LineSoft,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11, 4, 11, 4),
                Child = text,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 16)
            };
            return pill;
        }
    }
}
