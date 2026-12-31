using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using LuguanWang.Diag;
using LuguanWang.Interop;

namespace LuguanWang.Overlay
{
    /// <summary>
    /// The window the game sees and never notices.
    ///
    /// Four properties have to hold at once, and each one is easy to get wrong on its own:
    ///
    ///   transparent  — AllowsTransparency with a fully transparent background, so the board shows
    ///                  through between panels. WPF composites per-pixel alpha through a layered
    ///                  window; the cost is that the window cannot be a child of the game's, so it
    ///                  has to be positioned by hand (below).
    ///   click-through — WS_EX_TRANSPARENT. Without it every click on an empty part of the overlay
    ///                  is swallowed and the game never sees it, which is how overlays get players
    ///                  killed. Toggled off in interactive mode.
    ///   never focused — WS_EX_NOACTIVATE and ShowActivated=false. A window that takes the foreground
    ///                  from a fullscreen game minimises it; this one never does.
    ///   pixel-aligned — placed on the game's *client* rect in DIPs of that monitor's DPI, so a
    ///                  panel drawn "next to the tavern" is next to the tavern at 125% scaling too.
    ///
    /// The window covers the whole client area rather than being one small panel: moving four
    /// windows around a game every time it is resized is four chances to lag a frame behind. One
    /// surface, panels inside it.
    /// </summary>
    internal sealed class OverlayWindow : Window
    {
        private readonly GameLocator _locator;
        private readonly DispatcherTimer _follow;
        private IntPtr _hwnd;
        private IntPtr _game;
        private bool _interactive;
        private bool _hiddenByUser;
        private DateTime _lostForegroundAt = DateTime.MinValue;
        private DateTime _nextTopmost = DateTime.MinValue;

        /// <summary>How long the game may lose the foreground before the overlay hides itself.
        /// A loading screen or an alt-tab to a browser is longer than a frame, shorter than this.</summary>
        private static readonly TimeSpan HideDelay = TimeSpan.FromMilliseconds(600);

        public OverlayWindow(GameLocator locator)
        {
            _locator = locator;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = System.Windows.Media.Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ShowActivated = false;
            Focusable = false;
            Width = 1;
            Height = 1;
            Left = -10000;   // off-screen until the game is found: no white flash on start
            Top = -10000;

            _follow = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(150) };
            _follow.Tick += (s, e) => Follow();
        }

        public IntPtr Handle => _hwnd;

        /// <summary>True while the mouse may click the overlay (and type into it).</summary>
        public bool Interactive => _interactive;

        /// <summary>Set when the user asked for the overlay to stay out of the way (F8).</summary>
        public bool HiddenByUser
        {
            get => _hiddenByUser;
            set
            {
                _hiddenByUser = value;
                if (value) Hide();
                else Follow();
            }
        }

        public void Start()
        {
            Show();          // creates the handle; styles are applied in OnSourceInitialized
            _follow.Start();
            Follow();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            _hwnd = new WindowInteropHelper(this).Handle;
            ApplyStyles();
            Log.Write("overlay window " + _hwnd.ToString("X") + " created; dpi " + Native.GetDpiForWindow(_hwnd));
        }

        /// <summary>
        /// Interactive mode: the mouse works, the keyboard works, and the overlay may hold the
        /// foreground. Everything that keeps it out of the game's way is switched off while it is on,
        /// so this is the one state where a mis-click can reach the overlay instead of the board.
        /// </summary>
        public void SetInteractive(bool on)
        {
            if (_interactive == on) return;
            _interactive = on;
            ApplyStyles();
            if (on)
            {
                Activate();
                Focus();
            }
            else if (_game != IntPtr.Zero)
            {
                SetForegroundWindowBack(_game);
                if (_lostForegroundAt == DateTime.MinValue) _lostForegroundAt = DateTime.UtcNow;
            }
            Log.Write("interactive: " + on);
        }

        private void ApplyStyles()
        {
            if (_hwnd == IntPtr.Zero) return;
            long style = Native.GetExStyle(_hwnd);
            style |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW;

            if (_interactive)
            {
                style &= ~(long)(Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE);
            }
            else
            {
                style |= Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE;
            }

            Native.SetExStyle(_hwnd, style);

            // Re-assert z-order: a game that re-creates its swap chain, or another topmost window,
            // can end up above us and the overlay silently disappears behind the board.
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
        }

        private void Follow()
        {
            _game = _locator.Current;

            if (_game == IntPtr.Zero)
            {
                if (IsVisible) Hide();
                return;
            }

            IntPtr foreground = Native.GetForegroundWindow();
            bool ours = foreground == _hwnd;
            bool gameHasIt = foreground == _game;

            if (!gameHasIt && !(_interactive && ours) && !GameLocator.Uncovered(_game,foreground))
            {
                // Not foreground: hide, but not on the first frame. Alt-tabbing out and straight
                // back in is faster than the window would take to re-show, and a flicker there is
                // worse than a panel left up for half a second.
                if (_lostForegroundAt == DateTime.MinValue) _lostForegroundAt = DateTime.UtcNow;
                if (DateTime.UtcNow - _lostForegroundAt > HideDelay && IsVisible) Hide();
                return;
            }

            _lostForegroundAt = DateTime.MinValue;
            if (_hiddenByUser) return;

            Place();
            if (!IsVisible) Show();

            if (DateTime.UtcNow >= _nextTopmost)
            {
                _nextTopmost = DateTime.UtcNow.AddSeconds(2);
                Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
        }

        /// <summary>
        /// Lays the surface exactly over the game's client area. The client rect, not the window
        /// rect: a borderless game still has an invisible resize frame, and matching the window
        /// rect puts the overlay a few pixels off — enough that a panel meant to sit beside a card
        /// floats over it.
        /// </summary>
        private void Place()
        {
            if (!Native.GetClientRect(_game, out var rc)) return;

            var origin = new Native.POINT();
            if (!Native.ClientToScreen(_game, ref origin)) return;

            uint dpi = Native.GetDpiForWindow(_game);
            double scale = dpi > 0 ? dpi / 96.0 : 1.0;

            double left = origin.X / scale;
            double top = origin.Y / scale;
            double width = Math.Max(1, (rc.Right - rc.Left) / scale);
            double height = Math.Max(1, (rc.Bottom - rc.Top) / scale);

            // Only touch the properties that moved. Assigning all four every 150ms forces a layout
            // pass over every child panel, which is a measurable share of an idle overlay's CPU.
            if (Math.Abs(Left - left) > 0.5) Left = left;
            if (Math.Abs(Top - top) > 0.5) Top = top;
            if (Math.Abs(Width - width) > 0.5) Width = width;
            if (Math.Abs(Height - height) > 0.5) Height = height;
        }

        /// <summary>Hands the foreground back without the fake-input dance: the game is already the
        /// only other window in the user's mind, and a bare SetForegroundWindow is refused only when
        /// the calling process was never in front — which, here, it was.</summary>
        private static void SetForegroundWindowBack(IntPtr hwnd)
        {
            try { Native.SetForegroundWindow(hwnd); } catch { }
        }

        protected override void OnClosed(EventArgs e)
        {
            _follow.Stop();
            base.OnClosed(e);
        }
    }
}
