using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace TantrumsOverlay.Ui.Codex
{
    /// <summary>
    /// The hover preview in a window of its own. A child of the codex panel is clipped at the
    /// codex window's edge, so a card big enough to read could never be shown there; a separate
    /// layered window can sit at negative coordinates and run off the screen instead of shrinking
    /// the pictures to fit. It has no border, no background and no padding — just bare images.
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
                    SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE);
                }
                catch { /* click-through is a convenience, not a requirement */ }
            };
        }

        /// <summary>ShowGhost fills this directly: a vertical stack of the big renders and tokens.</summary>
        public StackPanel Stack => _stack;

        private double _desiredLeft, _desiredTop;    // where the caller wants the preview

        /// <summary>Left/top are DIPs. The preview may be wider than the caller expects (the
        /// golden pair, the kin strip) and a window parked past the monitor edge is a preview
        /// nobody can read, so the point is clamped onto the virtual screen after the content
        /// has sized itself — SizeChanged fires on every resize and re-clamps.</summary>
        public void ShowAt(double left, double top)
        {
            _desiredLeft = left;
            _desiredTop = top;
            Clamp();
            if (!IsVisible) Show();
        }

        private void Clamp()
        {
            double left = VirtualScreenRight - ActualWidth;
            double top = VirtualScreenBottom - ActualHeight;
            Left = Math.Max(VirtualScreenLeft, Math.Min(_desiredLeft, left));
            Top = Math.Max(VirtualScreenTop, Math.Min(_desiredTop, top));
        }

        private static double VirtualScreenLeft => SystemParameters.VirtualScreenLeft;
        private static double VirtualScreenTop => SystemParameters.VirtualScreenTop;
        private static double VirtualScreenRight => VirtualScreenLeft + SystemParameters.VirtualScreenWidth;
        private static double VirtualScreenBottom => VirtualScreenTop + SystemParameters.VirtualScreenHeight;

        public void HidePreview()
        {
            if (IsVisible) Hide();
        }
    }
}
