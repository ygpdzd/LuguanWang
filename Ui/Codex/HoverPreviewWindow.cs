using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using LuguanWang.Interop;

namespace LuguanWang.Ui.Codex
{
    /// <summary>
    /// The hover preview in a window of its own. A child of the codex panel is clipped at the
    /// codex window's edge, so a card big enough to read could never be shown there; a separate
    /// layered window can sit outside the codex without clipping. Its content is scaled to fit
    /// the monitor containing the hovered card. It has no border or window background.
    ///
    /// <para>WS_EX_TRANSPARENT | WS_EX_NOACTIVATE make it pure pixels: the pointer keeps reaching
    /// the wall underneath, so the preview neither steals focus nor sticks when the mouse leaves
    /// the tile it came from.</para>
    /// </summary>
    internal sealed class HoverPreviewWindow : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int style);

        private readonly StackPanel _stack = new StackPanel { Orientation = Orientation.Vertical };

        public HoverPreviewWindow(Window owner)
        {
            if (owner != null) Owner = owner;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            IsHitTestVisible = false;
            Content = _stack;
            // The content's measure happens after Show, and the golden render arriving later
            // resizes the window: every resize re-clamps so the preview stays on screen.
            SizeChanged += (s, e) => Clamp();

            SourceInitialized += (s, e) =>
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(this).Handle;
                    int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                    SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
                }
                catch { /* click-through is a convenience, not a requirement */ }
            };
        }

        /// <summary>ShowGhost fills this directly: a vertical stack of the big renders and tokens.</summary>
        public StackPanel Stack => _stack;

        private double _desiredLeft, _desiredTop;
        private Rect _screenBounds;

        /// <summary>Try each side at the requested size before reducing the preview.</summary>
        public void ShowBeside(Rect host, Rect screenBounds)
        {
            _screenBounds = screenBounds;
            _stack.LayoutTransform = Transform.Identity;
            _stack.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size natural = _stack.DesiredSize;
            const double edge = 12;
            double leftSpace = host.Left - screenBounds.Left - edge;
            double rightSpace = screenBounds.Right - host.Right - edge;
            double topSpace = host.Top - screenBounds.Top - edge;
            double bottomSpace = screenBounds.Bottom - host.Bottom - edge;
            double availableWidth = Math.Max(1, screenBounds.Width - edge * 2);
            double availableHeight = Math.Max(1, screenBounds.Height - edge * 2);

            bool fitsScreen = natural.Width <= availableWidth && natural.Height <= availableHeight;
            bool left = fitsScreen && natural.Width <= leftSpace;
            bool right = fitsScreen && natural.Width <= rightSpace;
            bool above = fitsScreen && natural.Height <= topSpace;
            bool below = fitsScreen && natural.Height <= bottomSpace;
            // Keep the preview beside the card when possible. If neither side fits, move it
            // above or below at its full size; scaling is the last resort.
            int direction = left ? 0 : right ? 1 : above ? 2 : below ? 3 : -1;
            double scale = fitsScreen ? 1 : Math.Min(
                availableWidth / Math.Max(1, natural.Width),
                availableHeight / Math.Max(1, natural.Height));
            if (direction < 0)
            {
                // No direction fits at full size. Prefer the side that needs the least shrink.
                double[] scales =
                {
                    Math.Min(leftSpace / Math.Max(1, natural.Width), availableHeight / Math.Max(1, natural.Height)),
                    Math.Min(rightSpace / Math.Max(1, natural.Width), availableHeight / Math.Max(1, natural.Height)),
                    Math.Min(topSpace / Math.Max(1, natural.Height), availableWidth / Math.Max(1, natural.Width)),
                    Math.Min(bottomSpace / Math.Max(1, natural.Height), availableWidth / Math.Max(1, natural.Width))
                };
                double best = 0;
                for (int i = 0; i < scales.Length; i++)
                    if (scales[i] > best) { best = scales[i]; direction = i; }
                // A very narrow gap is less useful than a slightly overlapping full-screen preview.
                if (best >= 0.55) scale = Math.Min(1, best);
                else { direction = rightSpace >= leftSpace ? 1 : 0; scale = Math.Min(1, scale); }
            }
            _stack.LayoutTransform = new ScaleTransform(scale, scale);
            _stack.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double width = _stack.DesiredSize.Width;
            double height = _stack.DesiredSize.Height;
            _desiredLeft = direction switch
            {
                0 => host.Left - width - edge,
                1 => host.Right + edge,
                _ => host.Left + (host.Width - width) / 2
            };
            _desiredTop = direction switch
            {
                2 => host.Top - height - edge,
                3 => host.Bottom + edge,
                _ => host.Top + (host.Height - height) / 2
            };
            Clamp();
            if (!IsVisible) Show();
        }

        private void Clamp()
        {
            if (_screenBounds.IsEmpty) return;
            // DesiredSize already includes LayoutTransform; ActualWidth/Height can still belong
            // to the previous card until the next layout pass completes.
            double width = _stack.DesiredSize.Width;
            double height = _stack.DesiredSize.Height;
            double right = _screenBounds.Right - width;
            double bottom = _screenBounds.Bottom - height;
            Left = Math.Max(_screenBounds.Left, Math.Min(_desiredLeft, right));
            Top = Math.Max(_screenBounds.Top, Math.Min(_desiredTop, bottom));
        }

        public void HidePreview()
        {
            if (IsVisible) Hide();
        }
    }
}
