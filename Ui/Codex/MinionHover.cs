using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LuguanWang.Data;
using LuguanWang.Game;

namespace LuguanWang.Ui.Codex
{
    /// <summary>Only enchantments gained by the captured minion. Its card face already shows
    /// combat numbers and keyword visuals.</summary>
    internal static class MinionHover
    {
        public static ToolTip Build(MinionInfo mn, CardStore store)
        {
            if (mn.Buffs.Count == 0 && !mn.Deity) return null;
            var details = new StackPanel { Width = 250 };
            details.Children.Add(Line(mn.Deity ? "神明记录" : "获得的效果", 11, Skin.Accent, true, 0));
            if (mn.Deity && mn.DeityProgress.HasValue)
                details.Children.Add(Line("唤醒进度  " + mn.DeityProgress.Value, 11, Skin.Text));
            var effects = new StackPanel();
            foreach (var buff in mn.Buffs.OrderBy(b => b.EntityId))
            {
                string id = buff.SourceCardId ?? buff.CardId;
                var source = store.ByExternalId(id);
                string label = source?.Name ?? (string.IsNullOrEmpty(id) ? "未识别效果" : id);
                if (buff.Attack != 0 || buff.Health != 0)
                    label += "  " + Signed(buff.Attack) + "/" + Signed(buff.Health);
                effects.Children.Add(Line("• " + label, 11, Skin.Text));
            }
            details.Children.Add(new ScrollViewer
            {
                Content = effects,
                MaxHeight = 350,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            });
            var tip = new ToolTip
            {
                Content = details,
                Background = Skin.Paper,
                BorderBrush = Skin.LineSoft,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10),
                Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint
            };
            ToolTipService.SetShowDuration(tip, 20000);
            return tip;
        }

        private static string Signed(int value) => value > 0 ? "+" + value : value.ToString();

        private static TextBlock Line(string text, double size, Brush color, bool bold = false, double top = 3) =>
            new TextBlock
            {
                Text = text,
                FontFamily = Skin.Face,
                FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = color,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, top, 0, 0)
            };
    }
}
