using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LuguanWang.Art;
using LuguanWang.Data;

namespace LuguanWang.Ui.Codex
{
    // The grid, hover and detail sheet all prefer a complete Chinese render. When
    // its printed values are stale, refill the original frame from client data.
    internal static class SpellFace
    {
        private static readonly Dictionary<string, BitmapImage> Pieces = new();
        private static readonly CultureInfo Chinese = CultureInfo.GetCultureInfo("zh-CN");
        private static readonly Typeface Font = new("Microsoft YaHei UI");

        public static async Task<(ImageSource Bitmap, bool Illustrated)> LoadAsync(ArtLoader loader, Card card,
            int width, bool golden, CancellationToken cancel)
        {
            var (image, illustrated) = await loader.GetFaceAsync(card, card.IsCodexSpell ? Math.Max(width, 320) : width, golden, cancel);
            if (!illustrated || !card.IsCodexSpell || golden) return (image, illustrated);
            cancel.ThrowIfCancellationRequested();
            return (Fill(card, image), false);
        }

        private static BitmapImage Piece(string name)
        {
            if (Pieces.TryGetValue(name, out var bitmap)) return bitmap;
            string path = Path.Combine(AppContext.BaseDirectory, "data", "spells", name + ".png");
            bitmap = new BitmapImage(new Uri(path, UriKind.Absolute));
            bitmap.Freeze();
            return Pieces[name] = bitmap;
        }

        private static DrawingImage Fill(Card card, ImageSource art)
        {
            // All coordinates refer to the uncropped 512 x 672 spell render. Tiered
            // spells offset the body to allow for the shield above the left corner.
            bool tiered = card.Tier > 0;
            var crop = tiered ? new Rect(28, 33, 439, 576) : new Rect(47, 64, 414, 543);
            var group = new DrawingGroup { ClipGeometry = new RectangleGeometry(crop) };
            using (var dc = group.Open())
            {
                dc.DrawRectangle(Brushes.Transparent, null, crop);
                var window = new Rect(99, 92, 310, 231);
                dc.DrawRectangle(art == null ? Brushes.Black : new ImageBrush(art) { Stretch = Stretch.UniformToFill }, null, window);
                dc.DrawImage(Piece("frame"), new Rect(0, 0, 512, 672));
                if (!card.HasCategory("spellcraft"))
                {
                    var footer = card.HasCategory("tavern") ? "tavern" : card.HasCategory("battlecruiser") ? "upgrade" : "other";
                    dc.DrawImage(Piece(footer), new Rect(88, 540, 332, 49));
                }
                if (tiered) dc.DrawImage(TierBadges.Icon(card.Tier.Value), new Rect(47, 33, 120, 128));
                if (card.Cost is > 0 and int cost)
                {
                    var coin = new Rect(45, tiered ? 165 : 86, 104, 104);
                    dc.DrawImage(Piece(cost <= 5 ? "coin" + cost : "coin"), coin);
                    if (cost > 5) Caption(dc, cost.ToString(), coin, 78);
                }
                Caption(dc, card.Name, new Rect(116, 311, 272, 36), 29);
                // Keep stat pairs together when WPF wraps Chinese text at a slash.
                string text = Regex.Replace(card.CurrentRules(false).Replace("\n", "").Replace(" ", ""),
                    @"[+-]\d+/[+-]\d+", m => string.Join("\u2060", m.Value.ToCharArray()));
                var rules = new FormattedText(text, Chinese, FlowDirection.LeftToRight, Font, 30,
                    new SolidColorBrush(Color.FromRgb(34, 24, 17)), 1) { MaxTextWidth = 260, TextAlignment = TextAlignment.Center };
                foreach (System.Text.RegularExpressions.Match match in Regex.Matches(card.Text ?? "", "<b>([^<]+)</b>"))
                {
                    string word = match.Groups[1].Value;
                    for (int i = text.IndexOf(word, StringComparison.Ordinal); i >= 0; i = text.IndexOf(word, i + word.Length, StringComparison.Ordinal))
                        rules.SetFontWeight(FontWeights.Bold, i, word.Length);
                }
                for (int size = 30; size >= 10; size--)
                {
                    rules.SetFontSize(size);
                    rules.LineHeight = size * 1.1;
                    if (rules.Height <= 121) break;
                }
                dc.DrawText(rules, new Point(124, 489 - rules.Height / 2));
            }
            var face = new DrawingImage(group);
            face.Freeze();
            return face;
        }

        private static void Caption(DrawingContext dc, string text, Rect box, double size)
        {
            var title = new FormattedText(text ?? "", Chinese, FlowDirection.LeftToRight, Font, size, Brushes.White, 1);
            title.SetFontWeight(FontWeights.Bold);
            if (title.Width > box.Width) title.SetFontSize(size * box.Width / title.Width);
            var glyphs = title.BuildGeometry(new Point(box.X + (box.Width - title.Width) / 2, box.Y + (box.Height - title.Height) / 2));
            dc.DrawGeometry(null, new Pen(Brushes.Black, size * .16) { LineJoin = PenLineJoin.Round }, glyphs);
            dc.DrawGeometry(Brushes.White, null, glyphs);
        }
    }
}
