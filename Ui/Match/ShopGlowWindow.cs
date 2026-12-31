using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using LuguanWang.Data;
using LuguanWang.Game;
using LuguanWang.Interop;

namespace LuguanWang.Ui.Match
{
    internal abstract class PassiveGameWindow : Window
    {
        protected PassiveGameWindow()
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowActivated = false;
            ShowInTaskbar = false;
            Topmost = true;
            Focusable = false;
            IsHitTestVisible = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var handle = new WindowInteropHelper(this).Handle;
            Native.SetExStyle(handle, Native.GetExStyle(handle) | Native.WS_EX_TOOLWINDOW
                | Native.WS_EX_NOACTIVATE | Native.WS_EX_TRANSPARENT);
        }

    }

    // The shop row is centered on the board and includes tavern spells in its slot spacing.
    internal sealed class ShopGlowWindow : PassiveGameWindow
    {
        private readonly Canvas _markers = new() { IsHitTestVisible = false };
        private string _layoutKey;
        public ShopGlowWindow() => Content = _markers;

        public void Update(MatchState match, double x, double y, double width, double height)
        {

            if (match is not { Live: true, Combat: false, LocalPlayerId: > 0, AlternateShop: false, Settlement:null }
                || match.ShopOffers.Count == 0 || Environment.TickCount64-match.WatchReadStarted>1500)
            {
                Hide();
                return;
            }

            var watched = CodexSettings.TrackedMinions.Concat(BuildLibrary.MissingCards(match)).ToHashSet(StringComparer.Ordinal);
            if (watched.Count == 0) { Hide(); return; }
            var hits = TrackingSlot.Shop(match).Where(slot=>watched.Contains(slot.Card))
                .Select(slot=>slot.Pos).ToArray();
            if (hits.Length == 0) { Hide(); return; }

            Left = x;
            Top = y;
            Width = width;
            Height = height;
            string key = $"{width}:{height}:{match.ShopOffers.Count}:{string.Join(',', hits)}";
            if (key != _layoutKey)
            {
                _layoutKey = key;
                _markers.Children.Clear();
                foreach (int position in hits)
                {
                    var slot = Slot(width,height,match.ShopOffers.Count,position,false);
                    AddRing(slot.X, slot.Y, BoardScale(width, height));
                }
            }
            if (!IsVisible) Show();
        }

        // The board scales with the client height; widescreen adds space at the sides.
        internal static double BoardScale(double width, double height) => Math.Min(height / 1080, width / 1440);

        internal static Point Slot(double width, double height, int count, int position, bool lower)
        {
            // Measured at 1920x1080, including spells in the upper row. The lower
            // row is slightly wider due to perspective. Seven portraits still fit at full pitch.
            double scale = BoardScale(width, height);
            double pitch = count > 7 ? 122 : lower ? 140 : 138;
            double offset = position - (count + 1) / 2.0;
            return new Point(width / 2 + offset * pitch * scale,
                height / 2 + (lower ? 46 : -138) * scale);
        }

        private void AddRing(double x, double y, double scale)
        {
            double w = 118 * scale, h = 150 * scale;
            var ring = new Ellipse
            {
                Width = w, Height = h, StrokeThickness = Math.Max(2, 3 * scale),
                Stroke = new SolidColorBrush(Color.FromRgb(255, 219, 128)),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = Color.FromRgb(255, 175, 42), ShadowDepth = 0,
                    Opacity = 1, BlurRadius = Math.Max(8, 18 * scale)
                }
            };
            Canvas.SetLeft(ring, x - w / 2);
            Canvas.SetTop(ring, y - h / 2);
            _markers.Children.Add(ring);
            ring.BeginAnimation(OpacityProperty, new DoubleAnimation(0.55, 1, TimeSpan.FromSeconds(0.85))
            {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            });
        }
    }
}
