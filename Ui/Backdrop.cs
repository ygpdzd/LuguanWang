using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TantrumsOverlay.Ui
{
    /// <summary>
    /// A stand-in for the board: the game's own palette (dark green table, warm rim light) drawn with
    /// two gradients and a handful of ellipses. It is not meant to look like Hearthstone — only to
    /// give the panels something to sit on, so their contrast can be judged the way it will actually
    /// be seen: over a dark, busy, moving picture.
    /// </summary>
    internal static class Backdrop
    {
        public static FrameworkElement Build(double width = 1600, double height = 900)
        {
            var root = new Grid();

            root.Children.Add(new Rectangle
            {
                Fill = new LinearGradientBrush(
                    Color.FromRgb(0x17, 0x23, 0x1C),
                    Color.FromRgb(0x08, 0x0C, 0x0A),
                    90)
            });

            var glow = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.32),
                GradientOrigin = new Point(0.5, 0.32),
                RadiusX = 0.62,
                RadiusY = 0.55
            };
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x3A, 0xC6, 0x9C, 0x4E), 0));
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xC6, 0x9C, 0x4E), 1));
            root.Children.Add(new Rectangle { Fill = glow });

            // The table: a wide, soft-edged slab where the minions would be.
            root.Children.Add(new Border
            {
                Width = Math.Min(980, width * 0.62),
                Height = Math.Min(430, height * 0.48),
                CornerRadius = new CornerRadius(18),
                Background = Skin.B(Color.FromArgb(0x30, 0x1E, 0x2E, 0x25)),
                BorderBrush = Skin.B(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 40, 0, 0)
            });

            // Eight hero portraits around the rim — just enough silhouettes to make panel edges read.
            var ring = new Canvas();
            double cx = width / 2, cy = height * 0.48, rx = width * 0.27, ry = height * 0.28;
            for (int i = 0; i < 8; i++)
            {
                double angle = Math.PI * (0.15 + i * 0.38);
                var dot = new Ellipse
                {
                    Width = 54,
                    Height = 54,
                    Fill = Skin.B(Color.FromArgb(0x2E, 0x3A, 0x2A, 0x1C)),
                    Stroke = Skin.B(Color.FromArgb(0x33, 0xC6, 0x9C, 0x4E)),
                    StrokeThickness = 1
                };
                Canvas.SetLeft(dot, cx + Math.Cos(angle) * rx);
                Canvas.SetTop(dot, cy + Math.Sin(angle) * ry * 0.55 + 40);
                ring.Children.Add(dot);
            }
            root.Children.Add(ring);

            return root;
        }
    }
}
