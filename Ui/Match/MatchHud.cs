using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Threading;
using System.Threading.Tasks;
using LuguanWang.Art;
using LuguanWang.Data;
using LuguanWang.Game;
using LuguanWang.Interop;
using LuguanWang.Overlay;
using LuguanWang.Ui.Codex;

namespace LuguanWang.Ui.Match
{
    /// <summary>
    /// One floating block over the game — the old toolkit's HUD shape, not the codex's single
    /// window: four small surfaces, each pinned inside the game's client rect at its own seat,
    /// each draggable on its own, each disappearing with the game. A block is interactive, so it
    /// is never click-through; only the block itself catches the mouse, the board around it does
    /// not notice the window exists.
    ///
    /// Dragging is deliberately picky about where it starts: tiles, chips and buttons keep their
    /// clicks, and the block moves only from its paper background.
    /// </summary>
    internal sealed class HudBlockWindow : Window
    {
        public enum Seat { Left, TopLeft, BottomLeft, TopCenter, TopWarband, TopRight, BottomRight, Effect }

        private readonly Seat _seat;
        private readonly string _positionKey;
        private readonly Border _surface;
        private bool _positionSaved;
        private int _effectSlot = -1;
        private readonly ScaleTransform _effectScale;
        private double _offX = double.NaN, _offY;     // seat inside the game's client rect, DIPs
        private double _gx, _gy, _gw, _gh;            // the game rect, remembered for the drag

        /// <summary>Shared-area click, for blocks whose whole body is a button — the 图鉴 pill.
        /// A press that releases without moving past the drag threshold clicks; a press that
        /// moves drags the window. Without it, a block drags from its paper and clicks only where
        /// its body says so — two areas, which is exactly what the pill must not have.</summary>
        public Action ClickAction;

        /// <summary>True while a drag owns this window: the follow timer must not re-pin it
        /// mid-drag, or the block fights the player's hand and "moves by itself".</summary>
        public volatile bool DragHold;

        /// <param name="bare">True skips the paper panel: the body floats with no background,
        /// no border, no padding — the pill is bare text, not text on a square plate.</param>
        public HudBlockWindow(Seat seat, FrameworkElement body, string tip, bool bare = false, string positionKey = null)
        {
            _seat = seat;
            _positionKey = positionKey;
            if (seat == Seat.Effect) _effectScale = new ScaleTransform(1, 1);
            CodexSettings.Load();
            if (!string.IsNullOrEmpty(_positionKey)
                && CodexSettings.TryGetHudPosition(_positionKey, out double savedX, out double savedY))
            {
                _offX = savedX;
                _offY = savedY;
                _positionSaved = true;
            }

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -20000;   // invisible until the follow timer pins it to the game
            Top = -20000;

            // Bare keeps a Border only as the drag/click surface: transparent backgrounds are
            // hit-testable, so the shared-area contract rides it exactly as the paper did.
            _surface = bare
                ? new Border
                {
                    Background = positionKey == "warband"
                        ? new SolidColorBrush(Color.FromArgb(0xA0, 0x36, 0x39, 0x3F))
                        : Brushes.Transparent,
                    CornerRadius = positionKey == "warband" ? new CornerRadius(10) : new CornerRadius(0),
                    Padding = positionKey == "warband" ? new Thickness(8, 5, 8, 8)
                        : seat == Seat.Effect ? new Thickness(0) : new Thickness(4),
                    Child = body
                }
                : Skin.Panel(body, padX: 9, padY: 7);
            _surface.MouseLeftButtonDown += TryDrag;
            _surface.MouseMove += DragThreshold;
            _surface.MouseLeftButtonUp += DragOrClick;
            _surface.ContextMenu = BuildMenu();
            if (tip != null) _surface.ToolTip = tip;
            Content = _surface;

            if (body != null) _surface.Child = body;
        }

        public IntPtr Handle { get; private set; }

        /// <summary>A block with no body hides; the follow timer skips it entirely.</summary>
        public bool HasBody => _surface.Child != null;

        public void SetDefaultSlot(int slot)
        {
            if (_seat != Seat.Effect || _positionSaved || _effectSlot == slot) return;
            _effectSlot = slot;
            _offX = double.NaN;
        }

        public void SetBody(FrameworkElement body)
        {
            if (body != null && _effectScale != null) body.LayoutTransform = _effectScale;
            _surface.Child = body;
            if (body == null && IsVisible) Hide();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Handle = new WindowInteropHelper(this).Handle;
            Native.SetToolWindow(Handle);
        }

        private static ContextMenu BuildMenu()
        {
            var menu = new ContextMenu();
            var exit = new MenuItem { Header = "退出悬浮块" };
            exit.Click += (s, e) => Application.Current.Shutdown();
            menu.Items.Add(exit);
            return menu;
        }

        /// <summary>
        /// Pins the block inside the game's client rect. First call picks the seat's default spot;
        /// a drag replaces it with the player's own, which then survives game moves and resizes.
        /// </summary>
        public void Place(double gx, double gy, double gw, double gh)
        {
            _gx = gx; _gy = gy; _gw = gw; _gh = gh;
            if (DragHold) return;   // a drag is moving this window; the seat must not fight it
            if (_effectScale != null)
            {
                double scale = Math.Clamp(1.083 * gh / 1080.0, 0.5, 3.0);
                if (Math.Abs(_effectScale.ScaleX - scale) > 0.001)
                    _effectScale.ScaleX = _effectScale.ScaleY = scale;
            }
            if (double.IsNaN(_offX) && ActualWidth > 10)
            {
                double w = ActualWidth, h = ActualHeight;
                switch (_seat)
                {
                    case Seat.Left: _offX = 8; _offY = Math.Max(8, (gh - h) / 2); break;
                    case Seat.TopLeft: _offX = 8; _offY = 8; break;
                    case Seat.BottomLeft: _offX = 8; _offY = Math.Max(8, gh - h - 8); break;
                    case Seat.TopCenter: _offX = Math.Max(8, (gw - w) / 2); _offY = 6; break;
                    case Seat.TopWarband: _offX = Math.Max(8, (gw - w) / 2); _offY = 68; break;
                    case Seat.TopRight: _offX = Math.Max(8, gw - w - 8); _offY = 8; break;
                    case Seat.BottomRight: _offX = Math.Max(8, gw - w - 8); _offY = Math.Max(8, gh - h - 8); break;
                    case Seat.Effect:
                        // The reference layout's first six places sit in two columns, three
                        // rows beside the local hero. Keep further effects in those columns
                        // above the first row, away from the hero and its action controls.
                        int column = _effectSlot % 2;
                        int row = _effectSlot / 2;
                        _offX = gw / 2 + (290 + 160 * column) * gh / 1080.0;
                        _offY = (836 + (row < 3 ? 44 * row : -44 * (row - 2))) * gh / 1080.0;
                        break;
                }
            }

            double left = gx + Math.Min(Math.Max(_offX, -ActualWidth + 70), Math.Max(0, gw - 70));
            double top = gy + Math.Min(Math.Max(_offY, 0), Math.Max(0, gh - 40));
            if (Math.Abs(Left - left) > 0.5) Left = left;
            if (Math.Abs(Top - top) > 0.5) Top = top;
        }

        private Point _press;          // where a shared-area press began
        private bool _pressArmed;      // captured, still deciding click vs drag

        private void TryDrag(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;

            if (ClickAction != null)
            {
                // Shared area: the press is armed, the mouse is held, and the first real move
                // turns it into a drag. A clean release clicks instead — see DragOrClick.
                _press = e.GetPosition(this);
                _pressArmed = true;
                _surface.CaptureMouse();
                e.Handled = true;
                return;
            }

            // Only the block's own paper drags. Anything the player means to click — a card tile,
            // a chip with a pointer cursor, a button — keeps its click.
            DependencyObject d = e.OriginalSource as DependencyObject;
            while (d != null && !ReferenceEquals(d, _surface))
            {
                if (d is CardTile || d is ButtonBase) return;
                if (d is FrameworkElement fe && fe.Cursor == Cursors.Hand) return;
                d = (d is Visual || d is Visual3D)
                    ? (DependencyObject)VisualTreeHelper.GetParent(d)
                    : LogicalTreeHelper.GetParent(d);
            }
            DragHold = true;
            try { DragMove(); } catch { }
            DragHold = false;
            if (!double.IsNaN(_offX)) { _offX = Left - _gx; _offY = Top - _gy; SavePosition(); }
            e.Handled = true;
        }

        /// <summary>The armed press crossed the drag threshold: it is a drag now, and the click
        /// it was holding in reserve dies here. DragMove consumes the button until release.</summary>
        private void DragThreshold(object sender, MouseEventArgs e)
        {
            if (!_pressArmed || e.LeftButton != MouseButtonState.Pressed) return;
            Point p = e.GetPosition(this);
            if (Math.Abs(p.X - _press.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(p.Y - _press.Y) < SystemParameters.MinimumVerticalDragDistance) return;

            _pressArmed = false;
            _surface.ReleaseMouseCapture();
            DragHold = true;
            try { DragMove(); } catch { }
            DragHold = false;
            if (!double.IsNaN(_offX)) { _offX = Left - _gx; _offY = Top - _gy; SavePosition(); }
        }

        /// <summary>The armed press released without becoming a drag: it was a click after all.</summary>
        private void DragOrClick(object sender, MouseButtonEventArgs e)
        {
            if (!_pressArmed) return;
            _pressArmed = false;
            _surface.ReleaseMouseCapture();
            if (e.ChangedButton == MouseButton.Left) ClickAction?.Invoke();
            e.Handled = true;
        }

        private void SavePosition()
        {
            if (!string.IsNullOrEmpty(_positionKey))
            {
                _positionSaved = true;
                CodexSettings.SetHudPosition(_positionKey, _offX, _offY);
            }
        }
    }

    /// <summary>
    /// The codex in its expanded form: not a window that opens — a panel that unfolds in place,
    /// pinned over the game's right blank column, below the 图鉴 pill. No taskbar entry, no
    /// frame, never activates on show; the pill toggles it away again. The board's click targets
    /// stay untouched: the right column is the board's dead space.
    /// </summary>
    internal sealed class CodexOverlayWindow : Window
    {
        private readonly Border _surface;
        private readonly CodexPanel _panel;

        public CodexOverlayWindow(CodexPanel panel)
        {
            _panel = panel;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -20000;
            Top = -20000;

            _surface = new Border
            {
                Background = Skin.Paper,          // the game's carved oak
                BorderBrush = Skin.Alpha(Skin.Gold, 0xB4),
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(10),
                Child = _panel
            };
            Content = _surface;

            // Escape folds the codex back into its pill — the same contract as the pill's toggle,
            // so whichever way the player dismisses it, the board comes back.
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape) return;
                if (_panel.DismissOverlay()) { e.Handled = true; return; }
                Hide();
                e.Handled = true;
            };
        }

        public IntPtr Handle { get; private set; }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Handle = new WindowInteropHelper(this).Handle;
            Native.SetToolWindow(Handle);
        }

        /// <summary>Pins the codex flush under the 图鉴 pill — right edges together — and runs it
        /// down to the bottom of the game's client rect (or the screen's work area when no game).
        /// With <paramref name="coverPill"/> the top edge starts at the pill's own top instead of
        /// its bottom: the expanded codex occupies the button's spot, growing out of it. Without a
        /// usable pill rect it falls back to the old top-right pin.</summary>
        public void PinTo(double gx, double gy, double gw, double gh,
            (double Left, double Top, double W, double H) pill = default, bool coverPill = false)
        {
            // The game's right side is a narrow empty column. Keep the codex at that column's
            // intended width instead of letting it grow with a wide desktop or a 4K client.
            double w = Math.Min(300, Math.Max(1, gw));
            Width = w;
            // Always use the game/client right edge. The pill can be dragged, but the expanded
            // codex should still snap back to the edge automatically.
            Left = gx + gw - w;
            bool p = pill.W > 10 && pill.H > 10;
            Top = p ? (coverPill ? pill.Top : pill.Top + pill.H) : gy + 44;
            Height = Math.Max(240, gy + gh - Top);
            if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
        }
    }

    /// <summary>
    /// The four HUD blocks and everything behind them: one GameLocator, one follow timer, one
    /// MatchWatcher. The blocks split the codex's 对局 mode into the pieces a player glances at
    /// mid-turn — the lobby's heroes (with last boards and codex links), the local player's place,
    /// the running counters, and the 图鉴 pill that unfolds the codex over the right column.
    ///
    /// Visibility follows the game the way the HUD overlay's does: the game must own the
    /// foreground (or one of ours must), and after a grace period without it the blocks step
    /// aside. The expanded codex counts as ours, so reading it keeps the blocks up.
    /// </summary>
    internal sealed class MatchHud : IDisposable
    {
        private readonly CardStore _store;
        private readonly ArtLoader _art;
        private readonly CodexPanel _panel;
        private readonly CodexOverlayWindow _codex;
        private readonly GameLocator _locator = new GameLocator("Hearthstone", "HearthstoneBeta");
        private readonly HudBlockWindow _heroes, _warband, _score, _stats, _pill;
        private readonly List<HudBlockWindow> _blocks;
        private readonly System.Collections.Generic.Dictionary<string, HudBlockWindow> _effectWindows =
            new System.Collections.Generic.Dictionary<string, HudBlockWindow>(StringComparer.Ordinal);
        private readonly Dictionary<string, FrameworkElement> _effectChips = new(StringComparer.Ordinal);
        private readonly Dictionary<string, TextBlock> _effectValues = new(StringComparer.Ordinal);
        private readonly List<ArtThumb> _effectArt = new();
        private readonly Dictionary<string, int> _effectSlots = new(StringComparer.Ordinal);
        private readonly DispatcherTimer _follow;
        private MatchWatcher _watcher;
        private string _headerKey = "";
        private string _disconnectLabel = "一键拔线";
        private int _selectedWarbandPlayerId;
        private MatchState _currentMatch;
        private DispatcherTimer _disconnectStatusTimer;
        private DateTime _lostForegroundAt = DateTime.MinValue;
        private DateTime _nextTopmost = DateTime.MinValue;
        private IntPtr _game;
        private double _rectX, _rectY, _rectW, _rectH;   // the game rect, remembered for the codex pin
        private bool _rectValid;
        private int _disconnecting;
        private DateTime _nextNativeHudPush = DateTime.MinValue;
        private const int DisconnectDelaySeconds = 1;

        /// <summary>True while a synthetic match drives the codex (--fake-match): the live
        /// reader's reports are ignored, and the blocks stay out of the way.</summary>
        public bool UseFake;
        public bool DemoShowWarband;

        /// <summary>Demo mode (--demo, always with a fake match): no game needed. The blocks sit
        /// on the desktop's work area as if it were the game's client rect, fed the fake state, so
        /// the layout can be checked — and screenshotted — without a match running.</summary>
        public bool Demo;

        /// <summary>Demo self-check: when set, the screen is copied to this PNG a moment after the
        /// blocks settle, and the tool quits — proof of the block layout without a human watching.</summary>
        public string ShotPath;

        /// <summary>非对局模式: while no game window exists, keep the 图鉴 pill (and with it the
        /// expanded codex) pinned to the desktop's work area, so the codex is usable before the
        /// game is even started. The moment the game appears, everything pins to it as usual.</summary>
        public bool Idle = true;

        private bool _idleLogged;

        /// <summary>Self-check without a game: copy the screen to this PNG a moment after the idle
        /// pill settles, then quit — proof that 非对局模式 shows something before launch.</summary>
        public string IdleShotPath;

        /// <summary>Self-check for the hover preview: unfold the codex, raise the preview on a
        /// visible tile without a pointer, then capture the desktop — the preview is a window of
        /// its own, so only a screen copy can prove it. Quits afterwards.</summary>
        public string GhostShotPath;

        public MatchHud(CardStore store, ArtLoader art, CodexPanel panel)
        {
            _store = store;
            _art = art;
            _panel = panel;
            _codex = new CodexOverlayWindow(panel);

            // Seats: the strip lives in the board's left blank column, the score tucks into the
            // bottom-left corner, the counters sit bottom-right, and the codex pill rides the
            // top-right corner. None of these cover the shop or the board's click targets.
            _heroes = new HudBlockWindow(HudBlockWindow.Seat.Left, null, null, positionKey: "heroes");
            _warband = new HudBlockWindow(HudBlockWindow.Seat.TopWarband, null, null, bare: true, positionKey: "warband");
            _score = new HudBlockWindow(HudBlockWindow.Seat.BottomLeft, null, "你的名次", positionKey: "score");
            // The disconnect control lives in this block; its default is deliberately top-left.
            _stats = new HudBlockWindow(HudBlockWindow.Seat.TopLeft, null, "对局信息 · 可拖动", positionKey: "stats");
            _pill = new HudBlockWindow(HudBlockWindow.Seat.TopRight, BuildPill(), "打开/拖动图鉴", bare: true, positionKey: "pill");
            _pill.ClickAction = () => OpenCodex();   // press-release clicks, press-move drags
            _blocks = new List<HudBlockWindow> { _heroes, _warband, _score, _stats, _pill };

            // The codex header's 收起 folds back to the pill — the same contract as the toggle.
            _panel.SetCollapse(CloseCodex);

            _follow = new DispatcherTimer(DispatcherPriority.Background)
                { Interval = TimeSpan.FromMilliseconds(300) };
            _follow.Tick += (s, e) => Follow();
        }

        public void Start()
        {
            BuildTray();
            // Keep the main actions discoverable while the reader is attaching to Hearthstone.
            RebuildStats(null);
            RebuildEffects(null);
            _follow.Start();
            if (IdleShotPath != null)
            {
                var idleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(3000) };
                idleTimer.Tick += (s, e) =>
                {
                    idleTimer.Stop();
                    LuguanWang.Diag.Log.Write($"idle shot: pill at ({_pill.Left:0},{_pill.Top:0}) size {_pill.ActualWidth:0}x{_pill.ActualHeight:0} vis={_pill.IsVisible}");
                    TakeShot(IdleShotPath);
                    Application.Current.Shutdown();
                };
                idleTimer.Start();
                return;
            }
            if (GhostShotPath != null)
            {
                // The codex must be laid out before its tiles exist, and the big renders need a
                // moment to decode; only then can a screen copy show the preview window itself.
                var openTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2600) };
                openTimer.Tick += (s, e) =>
                {
                    openTimer.Stop();
                    OpenCodex();
                    var previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
                    previewTimer.Tick += (s2, e2) =>
                    {
                        previewTimer.Stop();
                        bool ok = _panel.PreviewFirstVisible();
                        LuguanWang.Diag.Log.Write("ghost shot: preview " + (ok ? "open" : "no tile"));
                        var shotTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
                        shotTimer.Tick += (s3, e3) =>
                        {
                            shotTimer.Stop();
                            TakeShot(GhostShotPath);
                            Application.Current.Shutdown();
                        };
                        shotTimer.Start();
                    };
                    previewTimer.Start();
                };
                openTimer.Start();
                return;
            }
            if (UseFake)
            {
                // The fake match was fed into the codex before Start; echo it into the blocks
                // (in demo mode they show it on the desktop, otherwise they stay out of the way).
                Update(_codexPanelState());
                if (DemoShowWarband)
                {
                    int opponentId = _currentMatch?.Players.FirstOrDefault(p => !p.Local && p.CurrentOpponent)?.PlayerId ?? 0;
                    if (opponentId != 0) SelectWarband(opponentId);
                }
                if (Demo)
                {
                    foreach (HudBlockWindow b in _blocks)
                        if (b.HasBody && !b.IsVisible) b.Show();
                    if (ShotPath != null)
                    {
                        // The self-check shot wants the codex in its expanded form too.
                        OpenCodex();
                        var shotTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
                        shotTimer.Tick += (s, e) =>
                        {
                            shotTimer.Stop();
                            TakeShot(ShotPath);
                            Application.Current.Shutdown();
                        };
                        shotTimer.Start();
                    }
                }
                return;
            }
            _watcher = new MatchWatcher(
                state => Application.Current.Dispatcher.BeginInvoke(
                    new Action(() => Update(state)), DispatcherPriority.Background),
                LuguanWang.Diag.Log.Write);
            _watcher.Start();
            Follow();
        }

        public void Dispose()
        {
            _follow.Stop();
            _watcher?.Dispose();
            foreach (var thumb in _effectArt) thumb.Unload();
            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.Dispose();
                _tray = null;
            }
        }

        private System.Windows.Forms.NotifyIcon _tray;

        /// <summary>
        /// The tray icon: the one surface a user can always find. The floating blocks hide with the
        /// game, the codex folds into a pill, and none of them carry a taskbar entry — so "how do I
        /// get this thing back / how do I close it" needs an anchor that never moves. Left click
        /// opens the codex; the menu carries the same plus the exit.
        /// </summary>
        private void BuildTray()
        {
            if (_tray != null) return;

            var menu = new System.Windows.Forms.ContextMenuStrip { ShowImageMargin = false };
            var idleItem = new System.Windows.Forms.ToolStripMenuItem("非对局模式（不开游戏也显示）")
            {
                CheckOnClick = true,
                Checked = Idle
            };
            idleItem.CheckedChanged += (s, e) => Idle = idleItem.Checked;
            menu.Items.Add(idleItem);
            menu.Items.Add("打开控制中心", null, (s, e) => SettingsWindow.ShowFor(_panel));
            menu.Items.Add("打开图鉴", null, (s, e) => SettingsWindow.ShowFor(_panel, "codex"));
            menu.Items.Add("我的战绩", null, (s, e) => StatsWindow.ShowFor(_panel));
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("退出悬浮块", null, (s, e) => System.Windows.Application.Current.Shutdown());

            System.Drawing.Icon icon = null;
            try
            {
                // The tray carries the app's own crown medallion, decoded small from the same
                // pack resource the pill and the fold button draw.
                var uri = new System.Uri("pack://application:,,,/Assets/logo.png");
                var sbi = System.Windows.Media.Imaging.BitmapFrame.Create(uri);
                using var ms = new System.IO.MemoryStream();
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(sbi);
                enc.Save(ms);
                using var bmp = new System.Drawing.Bitmap(ms);
                icon = System.Drawing.Icon.FromHandle(bmp.GetHicon());
            }
            catch { }
            try { icon ??= System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath); } catch { }
            _tray = new System.Windows.Forms.NotifyIcon
            {
                Icon = icon ?? System.Drawing.SystemIcons.Application,
                Text = "炉管王 · 酒馆战棋助手",
                Visible = true,
                ContextMenuStrip = menu
            };
            _tray.MouseUp += (s, e) =>
            {
                if (e.Button == System.Windows.Forms.MouseButtons.Left) SettingsWindow.ShowFor(_panel);
            };
        }

        private MatchState _codexPanelState() => _panel.CurrentMatch;

        /// <summary>The 图鉴 pill's on-screen rect, for the codex to hang off. Zeroes while the
        /// pill is unmeasured — PinTo then falls back to its own top-right pin.</summary>
        private (double, double, double, double) PillRect() =>
            (_pill.Left, _pill.Top, _pill.ActualWidth, _pill.ActualHeight);

        /// <summary>Whole-screen copy through GDI — what the desktop actually shows, blocks and all.
        /// The desktop metrics are physical pixels; CopyFromScreen speaks the same unit.</summary>
        private void TakeShot(string path)
        {
            try
            {
                int w = Native.GetSystemMetrics(0), h = Native.GetSystemMetrics(1);   // SM_CXSCREEN / SM_CYSCREEN
                // Downscale to 1280 wide: enough to judge the layout, small enough to travel.
                double scale = Math.Min(1.0, 1280.0 / w);
                int dw = Math.Max(1, (int)Math.Round(w * scale)), dh = Math.Max(1, (int)Math.Round(h * scale));
                using var bmp = new System.Drawing.Bitmap(w, h);
                using (var g = System.Drawing.Graphics.FromImage(bmp))
                    g.CopyFromScreen(0, 0, 0, 0, new System.Drawing.Size(w, h));
                using var small = new System.Drawing.Bitmap(dw, dh);
                using (var g2 = System.Drawing.Graphics.FromImage(small))
                    g2.DrawImage(bmp, 0, 0, dw, dh);
                string full = System.IO.Path.GetFullPath(path);
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full));
                small.Save(full, System.Drawing.Imaging.ImageFormat.Png);
                Console.WriteLine("hud shot: " + full + " (" + dw + "x" + dh + ")");
            }
            catch (Exception ex) { LuguanWang.Diag.Log.Write("hud shot failed: " + ex.Message); }
        }

        // ------------------------------------------------------------- 对局状态

        private void Update(MatchState state)
        {
            _panel.FeedMatch(state);
            PushNativeHud(state);
            if (state is { Live: true, Combat: true } && _currentMatch is { Live: true, Combat: false })
            {
                _selectedWarbandPlayerId = 0;
                _warband.SetBody(null);
            }
            _currentMatch = state;
            if (state is not { Live: true } && _selectedWarbandPlayerId != 0)
            {
                _selectedWarbandPlayerId = 0;
                _warband.SetBody(null);
            }
            string key = state?.HeaderKey() ?? "";
            if (key == _headerKey) return;
            _headerKey = key;
            RebuildHeroes(state);
            RebuildWarband(state);
            RebuildScore(state);
            RebuildStats(state);
            RebuildEffects(state);
        }

        private void PushNativeHud(MatchState state)
        {
            if (DateTime.UtcNow < _nextNativeHudPush) return;
            _nextNativeHudPush = DateTime.UtcNow.AddMilliseconds(500);
            string payload = state is { Live: true }
                ? "turn=" + state.Turn + ";tier=" + state.Tier + ";combat=" + (state.Combat ? 1 : 0)
                    + ";spell=" + state.SpellAttack + "/" + state.SpellHealth
                    + ";gem=" + state.GemAttack + "/" + state.GemHealth
                    + ";elemental=" + state.ElementalAttack + "/" + state.ElementalHealth
                : "turn=-;tier=-;combat=0;spell=0/0;gem=0/0;elemental=0/0";
            _ = ReplayWatcher.PushInternalHudAsync(payload);
        }

        /// <summary>The lobby strip: one vertical column down the board's left blank area, each
        /// seat a compact row — hero portrait, tier shield, name. Clicking a portrait opens that
        /// player's captured board in its own draggable strip at the top of the game.</summary>
        private void RebuildHeroes(MatchState m)
        {
            if (m == null || !m.Live || m.Players.Count == 0)
            {
                _heroes.SetBody(null);
                return;
            }
            int localId = m.Players.FirstOrDefault(p => p.Local)?.PlayerId ?? 0;
            var col = new StackPanel();
            foreach (var p in m.Players
                .OrderBy(p => p.Local ? 0 : 1)
                .ThenBy(p => p.Place == 0 ? 99 : p.Place))
            {
                var seat = new StackPanel { Margin = new Thickness(0, 0, 0, 7) };
                if (p.Dead) seat.Opacity = 0.4;

                var line = new StackPanel { Orientation = Orientation.Horizontal };

                Card hero = Resolve(p.HeroCardId);
                if (hero != null)
                {
                    var tile = new CardTile(hero, _art, 44);
                    if (!p.Local)
                    {
                        int playerId = p.PlayerId;
                        tile.Activate += t => SelectWarband(playerId);
                        tile.ToolTip = hero.Name + "　—　点击查看上次交战战队";
                    }
                    line.Children.Add(tile);
                    Dispatcher.CurrentDispatcher.BeginInvoke(
                        new Action(() => tile.Load()), DispatcherPriority.Background);
                }
                else
                {
                    var unknownHero = new Border
                    {
                        Width = 44,
                        Height = Math.Round(44 * CardTile.Aspect),
                        Background = Skin.Alpha(Skin.Gold, 0x12),
                        CornerRadius = new CornerRadius(5),
                        BorderBrush = Skin.LineSoft,
                        BorderThickness = new Thickness(1),
                        Child = new TextBlock
                        {
                            Text = "?",
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                            Foreground = Skin.Muted
                        },
                        Cursor = p.Local ? Cursors.Arrow : Cursors.Hand,
                        ToolTip = p.Local ? null : "点击查看上次交战战队"
                    };
                    if (!p.Local)
                    {
                        int playerId = p.PlayerId;
                        unknownHero.MouseLeftButtonUp += (s, e) => { SelectWarband(playerId); e.Handled = true; };
                    }
                    line.Children.Add(unknownHero);
                }

                var info = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 0, 0)
                };
                var head = new StackPanel { Orientation = Orientation.Horizontal };
                if (p.Place > 0 && !p.Local)
                    head.Children.Add(new TextBlock
                    {
                        Text = p.Place + ".",
                        FontSize = 9,
                        FontFamily = Skin.Face,
                        Foreground = Skin.Muted,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 3, 0)
                    });
                head.Children.Add(new TextBlock
                {
                    Text = (p.TeammateId > 0 && p.TeammateId == localId ? "队友·" : "")
                         + (p.Name ?? "玩家 " + p.PlayerId),
                    FontSize = 10,
                    FontFamily = Skin.Face,
                    Foreground = p.Local ? Skin.Accent : p.CurrentOpponent ? Skin.Text : Skin.Muted,
                    MaxWidth = 62,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                });
                info.Children.Add(head);
                if (TierBadges.Icon(p.Tier) is ImageSource shield)
                    info.Children.Add(new Image
                    {
                        Source = shield,
                        Height = 12,
                        Width = Math.Round(12 * TierBadges.Aspect),
                        HorizontalAlignment = HorizontalAlignment.Left,
                        Margin = new Thickness(0, 2, 0, 0)
                    });
                line.Children.Add(info);
                seat.Children.Add(line);

                col.Children.Add(seat);
            }
            _heroes.SetBody(col);
        }

        private void SelectWarband(int playerId)
        {
            _selectedWarbandPlayerId = _selectedWarbandPlayerId == playerId ? 0 : playerId;
            RebuildWarband(_currentMatch);
        }

        /// <summary>The selected rival's last captured board, separate from the lobby portraits.
        /// The on-card gems show the captured numbers; hovering lists only gained effects.</summary>
        private void RebuildWarband(MatchState m)
        {
            if (m is not { Live: true } || _selectedWarbandPlayerId == 0)
            {
                _warband.SetBody(null);
                return;
            }

            PlayerInfo player = m.Players.FirstOrDefault(p => p.PlayerId == _selectedWarbandPlayerId);
            if (player == null)
            {
                _selectedWarbandPlayerId = 0;
                _warband.SetBody(null);
                return;
            }

            var panel = new StackPanel();
            var header = new DockPanel { LastChildFill = false, Margin = new Thickness(3, 0, 3, 4) };
            var close = new TextBlock
            {
                Text = "×",
                FontSize = 19,
                Foreground = Skin.Muted,
                Cursor = Cursors.Hand,
                ToolTip = "收起战队",
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                    { Color = Colors.Black, BlurRadius = 3, ShadowDepth = 1, Opacity = 0.9 }
            };
            close.MouseLeftButtonUp += (s, e) =>
            {
                _selectedWarbandPlayerId = 0;
                _warband.SetBody(null);
                e.Handled = true;
            };
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            panel.Children.Add(header);

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            bool hasBoard = m.LastBoards.TryGetValue(player.PlayerId, out var board) && board.Count > 0;
            if (hasBoard)
            {
                foreach (MinionInfo mn in board.OrderBy(x => x.Position).Take(7))
                {
                    Card card = Resolve(mn.CardId);
                    if (card == null) continue;
                    var tile = new BoardTile(card, _art, 90, mn.Attack, mn.Health, mn.Keywords, mn.Golden)
                    {
                        Margin = new Thickness(2, 0, 2, 0),
                        ToolTip = MinionHover.Build(mn, _store)
                    };
                    ToolTipService.SetInitialShowDelay(tile, 200);
                    ToolTipService.SetShowDuration(tile, 20000);
                    row.Children.Add(tile);
                    Dispatcher.CurrentDispatcher.BeginInvoke(
                        new Action(tile.Load), DispatcherPriority.Background);
                }
            }
            if (row.Children.Count == 0)
                row.Children.Add(new TextBlock
                {
                    Text = hasBoard ? "已记录战队，但卡牌资料尚未匹配" : "尚无与该英雄交战的战队记录",
                    FontFamily = Skin.Face,
                    FontSize = 11,
                    Foreground = Skin.Muted,
                    Margin = new Thickness(4, 3, 4, 3)
                });
            panel.Children.Add(row);
            _warband.SetBody(panel);
        }

        /// <summary>The local player's place, and the tavern tier it rides on.</summary>
        private void RebuildScore(MatchState m)
        {
            PlayerInfo me = m?.Players.FirstOrDefault(p => p.Local);
            if (m is not { Live: true } || me == null)
            {
                _score.SetBody(null);
                return;
            }
            var col = new StackPanel();
            col.Children.Add(new TextBlock
            {
                Text = me.Place > 0 ? "第 " + me.Place + " 名" : "名次 —",
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                FontFamily = Skin.Face,
                Foreground = Skin.Accent
            });
            if (me.Tier > 0)
                col.Children.Add(new TextBlock
                {
                    Text = "酒馆 " + me.Tier + " 级",
                    FontSize = 10,
                    FontFamily = Skin.Face,
                    Foreground = Skin.Muted,
                    Margin = new Thickness(0, 1, 0, 0)
                });
            _score.SetBody(col);
        }

        /// <summary>The counters, one chip each, only when the game has a number on them. The three
        /// that answer "what should I buy" jump into the codex drawer that would answer it.</summary>
        private void RebuildStats(MatchState m)
        {
            var row = new WrapPanel { Orientation = Orientation.Horizontal, MaxWidth = 580 };
            if (m is { Live: true } live)
            {
                if (live.Turn > 0)
                    row.Children.Add(Chip($"第 {live.Turn} 回合 · {(live.Combat ? "战斗" : "招募")} · {(live.Duos ? "双打" : "单打")}", null));
                if (live.Gold > 0)
                    row.Children.Add(Chip(live.Gold + "/" + (live.MaxGold > 0 ? live.MaxGold : 10) + " 金", null));
            }
            row.Children.Add(Chip("我的战绩", () => SettingsWindow.ShowFor(_panel, "history")));
            // Keep the only disconnect control at the far right of the bottom-right block.
            row.Children.Add(Chip(_disconnectLabel, DisconnectHearthstone));
            _stats.SetBody(row);
        }

        /// <summary>Drop one established TCP connection owned by the Hearthstone process. The
        /// operation runs off the WPF thread because the native TCP table can briefly block while
        /// the game is changing connections. It never disables an adapter or touches other apps.</summary>
        private async void DisconnectHearthstone()
        {
            if (Interlocked.Exchange(ref _disconnecting, 1) != 0) return;
            try
            {
                LuguanWang.Diag.Log.Write("hearthstone disconnect: button clicked");
                _disconnectLabel = "拔线中…";
                _tray?.ShowBalloonTip(1500, "炉管王", "拔线中…", System.Windows.Forms.ToolTipIcon.Info);
                if (_stats.HasBody) RebuildStats(_panel.CurrentMatch);
                // HDT waits briefly before deleting the TCP row so the current game action can
                // settle; keep the same timing for the in-game button.
                await Task.Delay(TimeSpan.FromSeconds(DisconnectDelaySeconds));
                HearthstoneDisconnect.Result result;
                try
                {
                    // Prefer the in-client endpoint. It can select the connection from the
                    // actual Hearthstone PID without the desktop process racing a reconnect.
                    string internalReply = await ReplayWatcher.InternalAsync("disconnect");
                    if (internalReply.StartsWith("disconnected ", StringComparison.Ordinal))
                        result = HearthstoneDisconnect.Result.Ok(internalReply.Substring("disconnected ".Length));
                    else
                        result = await Task.Run(() => HearthstoneDisconnect.Disconnect());
                }
                catch (TimeoutException)
                {
                    // Older installs may not have the embedded plugin yet.
                    result = await Task.Run(() => HearthstoneDisconnect.Disconnect());
                }
                string text = result.Success
                    ? "已断开炉石连接" + (string.IsNullOrEmpty(result.Message) ? "" : "（" + result.Message + "）")
                    : result.Message;
                _tray?.ShowBalloonTip(2500, result.Success ? "炉管王" : "拔线失败", text,
                    result.Success ? System.Windows.Forms.ToolTipIcon.Info : System.Windows.Forms.ToolTipIcon.Error);
                LuguanWang.Diag.Log.Write(result.Success ? "hearthstone disconnect: " + text : "hearthstone disconnect failed: " + text);
                ShowDisconnectResult(result.Success ? "已拔线" : "拔线失败");
                if (_stats.HasBody) RebuildStats(_panel.CurrentMatch);
            }

            catch (Exception ex)
            {
                _tray?.ShowBalloonTip(2500, "拔线失败", ex.Message, System.Windows.Forms.ToolTipIcon.Error);
                LuguanWang.Diag.Log.Write("hearthstone disconnect exception: " + ex);
                ShowDisconnectResult("拔线失败");
                if (_stats.HasBody) RebuildStats(_panel.CurrentMatch);
            }
            finally
            {
                Interlocked.Exchange(ref _disconnecting, 0);
            }
        }

        private void RebuildEffects(MatchState m)
        {
            if (m is not { Live: true }) _effectSlots.Clear();
            var active = m is { Live: true }
                ? m.Effects.Where(e => !string.IsNullOrEmpty(e.Id) && !string.IsNullOrEmpty(e.Text)).ToList()
                : new System.Collections.Generic.List<MatchEffectInfo>();
            var activeIds = new System.Collections.Generic.HashSet<string>(active.Select(e => e.Id),
                StringComparer.Ordinal);
            foreach (var previous in _effectWindows)
                if (!activeIds.Contains(previous.Key)) previous.Value.SetBody(null);

            foreach (var effect in active)
            {
                if (!_effectSlots.TryGetValue(effect.Id, out int slot))
                {
                    slot = 0;
                    while (_effectSlots.Values.Contains(slot)) slot++;
                    _effectSlots.Add(effect.Id, slot);
                }
                if (!_effectWindows.TryGetValue(effect.Id, out var window))
                {
                    window = new HudBlockWindow(HudBlockWindow.Seat.Effect, null, null,
                        bare: true, positionKey: "effect." + effect.Id);
                    window.ClickAction = effect.Id switch
                    {
                        "spell" => () => OpenCodex("tavernspell"),
                        "gem" => () => OpenCodex("Quilboar", tribe: true),
                        "elemental" or "elementalShop" => () => OpenCodex("Elemental", tribe: true),
                        _ => null
                    };
                    _effectWindows.Add(effect.Id, window);
                    _blocks.Add(window);
                }
                window.SetDefaultSlot(slot);
                if (!_effectChips.TryGetValue(effect.Id, out var chip))
                {
                    chip = EffectChip(effect, out var value);
                    _effectChips.Add(effect.Id, chip);
                    _effectValues.Add(effect.Id, value);
                }
                _effectValues[effect.Id].Text = effect.Text;
                if (!window.HasBody)
                    window.SetBody(chip);
            }
        }

        // The reference HUD uses the art of a representative card, not a written effect name.
        // Several reference IDs are absent from our curated card set; those use vector marks.
        private static readonly Dictionary<string, string> EffectArtIds = new(StringComparer.Ordinal)
        {
            ["spell"] = "BG28_168", ["gold"] = "BG28_800", ["maxGold"] = "BG28_805",
            ["refresh"] = "BGS_116", ["fodder"] = "BG35_150t", ["shop"] = "BG28_886",
            ["shopOne"] = "BG34_444", ["barrage"] = "BG34_689", ["gem"] = "BG20_GEM",
            ["undead"] = "BG25_011", ["elemental"] = "BG32_841",
            ["elementalShop"] = "BG28_707", ["whelp"] = "BG22_HERO_305t",
            ["deity"] = "BGFYM_000", ["volumizer"] = "BG34_170t",
            ["lobster"] = "BG36_202", ["beetle"] = "BG28_603t"
        };

        private FrameworkElement EffectChip(MatchEffectInfo effect, out TextBlock valueBlock)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var symbol = new Border
            {
                Width = 36, Height = 36, CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(Color.FromRgb(0x34, 0x40, 0x52)),
                Child = new Path { Data = Geometry.Parse(EffectMark(effect.Id)),
                    Stroke = new SolidColorBrush(Skin.GoldHot),
                    StrokeThickness = 1.8, Fill = Brushes.Transparent, Stretch = Stretch.Uniform,
                    Margin = new Thickness(5) }
            };
            var icon = new Grid { Width = 36, Height = 36, Margin = new Thickness(0, 0, 6, 0) };
            icon.Children.Add(symbol);
            if (EffectArtIds.TryGetValue(effect.Id, out var id) && _store.ByExternalId(id) is Card card)
            {
                var thumb = new ArtThumb(card, _art, 36, oval: true)
                    { Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
                _effectArt.Add(thumb);
                icon.Children.Add(thumb);
                thumb.Load();
            }
            row.Children.Add(icon);
            valueBlock = new TextBlock
            {
                Text = effect.Text,
                FontFamily = Skin.Face,
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                Foreground = Skin.Text,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(valueBlock);
            var chip = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x20, 0x1B, 0x16)),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(1, 1, 9, 1),
                ToolTip = effect.Label,
                Child = row
            };
            return chip;
        }

        private static string EffectMark(string id) => id switch
        {
            "gold" or "maxGold" => "M12 3 A9 9 0 1 1 11.9 3 Z M12 7 L12 17 M8 9 L16 9 M8 15 L16 15",
            "refresh" or "fodder" => "M4 12 A8 8 0 1 1 9 19 M4 12 L4 5 M4 12 L11 12",
            "shop" or "shopOne" => "M3 9 L5 4 L19 4 L21 9 L19 12 L19 20 L5 20 L5 12 Z M9 20 L9 13 L15 13 L15 20",
            "barrage" or "spell" => "M12 2 L14 9 L21 12 L14 15 L12 22 L10 15 L3 12 L10 9 Z",
            "gem" => "M7 4 L17 4 L22 10 L12 21 L2 10 Z M2 10 L22 10 M7 4 L12 10 L17 4",
            "elemental" or "elementalShop" => "M12 2 L18 9 L16 17 L12 22 L8 17 L6 9 Z",
            "volumizer" => "M4 20 L4 13 L9 13 L9 8 L15 8 L15 4 L20 4 L20 20 Z",
            "lobster" => "M4 5 L9 9 L12 5 L15 9 L20 5 M6 11 L9 17 L12 20 L15 17 L18 11",
            "beetle" => "M12 4 C5 4 4 10 5 16 C7 23 17 23 19 16 C20 10 19 4 12 4 Z M12 4 L12 21 M4 10 L20 10",
            "undead" => "M12 3 C6 3 4 8 5 14 L8 17 L8 21 L16 21 L16 17 L19 14 C20 8 18 3 12 3 Z M8 11 L10 11 M14 11 L16 11",
            "whelp" => "M3 18 L8 8 L12 13 L16 8 L21 18 L15 16 L12 21 L9 16 Z",
            "deity" => "M12 2 L15 9 L22 12 L15 15 L12 22 L9 15 L2 12 L9 9 Z M12 9 A3 3 0 1 1 11.9 9 Z",
            _ => "M12 2 L20 12 L12 22 L4 12 Z"
        };

        private void ShowDisconnectResult(string label)
        {
            _disconnectLabel = label;
            _disconnectStatusTimer?.Stop();
            _disconnectStatusTimer = new DispatcherTimer(DispatcherPriority.Background)
                { Interval = TimeSpan.FromSeconds(3) };
            _disconnectStatusTimer.Tick += (s, e) =>
            {
                _disconnectStatusTimer.Stop();
                _disconnectLabel = "一键拔线";
                if (_stats.HasBody) RebuildStats(_panel.CurrentMatch);
            };
            _disconnectStatusTimer.Start();
        }

        private static FrameworkElement Chip(string text, Action onClick)
        {
            var chip = new Border
            {
                Background = Skin.Alpha(Skin.Gold, 0x14),
                BorderBrush = Skin.LineSoft,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(9, 3, 9, 3),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = onClick != null ? Cursors.Hand : Cursors.Arrow,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 11.5,
                    FontFamily = Skin.Face,
                    Foreground = Skin.Text,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            if (onClick != null)
                chip.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return chip;
        }

        private FrameworkElement BuildPill()
        {
            // The plugin's own emblem, no plate, no rim: the badge itself is the button. A soft
            // dark shadow keeps it readable over any game backdrop — bright art under it cannot
            // wash the edges out.
            var logo = Skin.Logo(51);
            logo.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 7,
                ShadowDepth = 1,
                Opacity = 0.95
            };
            return new Border
            {
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Padding = new Thickness(1),   // the shadow's blur must not be clipped by the window edge
                Child = logo
            };   // the click rides the window's ClickAction — press-up clicks, press-move drags
        }

        /// <summary>The pill's contract: fold, unfold. With a tab or a card to show, it expands
        /// and navigates; with nothing given it toggles — the same click that expanded the codex
        /// folds it back over the board. Unfolding is the pill growing into the codex: the pill
        /// steps aside and the panel takes the spot, its top edge at the pill's own top; folding
        /// shrinks it back to the two-character button.</summary>
        private void OpenCodex(string tab = null, string detail = null, bool tribe = false)
        {
            if (_codex.IsVisible && tab == null && detail == null)
            {
                CloseCodex();
                return;
            }

            if (_rectValid) _codex.PinTo(_rectX, _rectY, _rectW, _rectH, PillRect(), coverPill: true);
            if (!_codex.IsVisible) _codex.Show();
            if (_pill.IsVisible) _pill.Hide();   // the button has become the codex
            try
            {
                if (tab != null) _panel.ShowTab(tab);
                if (tribe && tab != null) _panel.ShowTribe(tab);
                if (detail != null) _panel.ShowDetailFor(detail);
            }
            catch { }
        }

        /// <summary>Folds the codex back into the pill — however it was dismissed (收起 in the
        /// header, Escape, a pill or tray toggle). The button returns where the panel stood.</summary>
        private void CloseCodex()
        {
            _codex.Hide();
            if (!_pill.IsVisible) _pill.Show();
        }

        /// <summary>The snapshot card behind an id read out of the client — the same suffix-strip
        /// the codex panel does for its own wall.</summary>
        private Card Resolve(string cardId)
        {
            var card = _store.ByExternalId(cardId);
            if (card == null && !string.IsNullOrEmpty(cardId))
            {
                string stripped = Regex.Replace(cardId, @"(t\d+)?e?\d*$", "");
                if (stripped != cardId && stripped.Length > 4) card = _store.ByExternalId(stripped);
            }
            return card;
        }

        // ------------------------------------------------------------- 跟随游戏

        /// <summary>
        /// The one timer all four blocks ride. Finds the game, converts its client rect into the
        /// window's DIPs at the game's own DPI, pins each block, and manages visibility: no game,
        /// no blocks; a game that lost the foreground hides them after a beat, unless one of ours
        /// holds the foreground (reading the codex must not blank the HUD).
        /// </summary>
        private void Follow()
        {
            if (Demo)
            {
                // No game to follow: the desktop's work area plays the game's client rect, so the
                // four seats still land where they would in a match.
                var wa = SystemParameters.WorkArea;
                _rectX = wa.Left; _rectY = wa.Top; _rectW = wa.Width; _rectH = wa.Height;
                _rectValid = true;
                foreach (HudBlockWindow b in _blocks)
                {
                    if (b == _pill && _codex.IsVisible) continue;   // expanded: the codex IS the pill
                    if (!b.HasBody) continue;
                    b.Place(wa.Left, wa.Top, wa.Width, wa.Height);
                    if (!b.IsVisible) b.Show();
                }
                if (_codex.IsVisible && _rectValid)
                    _codex.PinTo(_rectX, _rectY, _rectW, _rectH, PillRect(), coverPill: true);
                return;
            }

            _game = _locator.Current;
            if (_game == IntPtr.Zero)
            {
                if (Idle)
                {
                    // 非对局模式: no game — the desktop's work area plays the game's client rect
                    // for the 图鉴 pill alone, so the codex is reachable before a match starts.
                    // The match blocks (heroes/score/stats) have nothing to say out here and hide.
                    var wa = SystemParameters.WorkArea;
                    _rectX = wa.Left; _rectY = wa.Top; _rectW = wa.Width; _rectH = wa.Height;
                    _rectValid = true;
                    foreach (HudBlockWindow b in _blocks)
                    {
                        if (b == _pill)
                        {
                            if (_codex.IsVisible) continue;   // expanded: the codex IS the pill
                            b.Place(wa.Left, wa.Top, wa.Width, wa.Height);
                            if (!b.IsVisible) b.Show();
                        }
                        else if (b.IsVisible) b.Hide();
                    }
                    if (_codex.IsVisible) _codex.PinTo(_rectX, _rectY, _rectW, _rectH, PillRect(), coverPill: true);
                    if (!_idleLogged && _pill.IsVisible)
                    {
                        _idleLogged = true;
                        LuguanWang.Diag.Log.Write($"idle: pill at ({_pill.Left:0},{_pill.Top:0}) size {_pill.ActualWidth:0}x{_pill.ActualHeight:0}");
                    }
                    _lostForegroundAt = DateTime.MinValue;
                    return;
                }

                foreach (HudBlockWindow b in _blocks) if (b.IsVisible) b.Hide();
                if (_codex.IsVisible) _codex.Hide();
                _lostForegroundAt = DateTime.MinValue;
                return;
            }
            if (!Native.GetClientRect(_game, out var rc)) return;

            var origin = new Native.POINT();
            if (!Native.ClientToScreen(_game, ref origin)) return;

            uint dpi = Native.GetDpiForWindow(_game);
            double scale = dpi > 0 ? dpi / 96.0 : 1.0;
            double gx = origin.X / scale, gy = origin.Y / scale;
            double gw = Math.Max(1, (rc.Right - rc.Left) / scale);
            double gh = Math.Max(1, (rc.Bottom - rc.Top) / scale);
            _rectX = gx; _rectY = gy; _rectW = gw; _rectH = gh;
            _rectValid = true;

            IntPtr fg = Native.GetForegroundWindow();
            // Hearthstone often puts focus on a child/render window rather than the top-level
            // handle selected by GameLocator. Compare process ids as well, otherwise the HUD
            // disappears even while the game is visibly in front.
            bool gameForeground = fg == _game;
            if (!gameForeground && fg != IntPtr.Zero && _game != IntPtr.Zero)
            {
                Native.GetWindowThreadProcessId(fg, out uint fgPid);
                Native.GetWindowThreadProcessId(_game, out uint gamePid);
                gameForeground = fgPid != 0 && fgPid == gamePid;
            }
            bool ours = gameForeground || fg == _codex.Handle || _blocks.Any(b => fg == b.Handle);

            if (!ours)
            {
                if (_lostForegroundAt == DateTime.MinValue) _lostForegroundAt = DateTime.UtcNow;
                if (DateTime.UtcNow - _lostForegroundAt > TimeSpan.FromMilliseconds(800))
                {
                    foreach (HudBlockWindow b in _blocks) if (b.IsVisible) b.Hide();
                    if (_codex.IsVisible) _codex.Hide();
                    return;
                }
            }
            else
            {
                _lostForegroundAt = DateTime.MinValue;
            }

            foreach (HudBlockWindow b in _blocks)
            {
                if (b == _pill && _codex.IsVisible) continue;   // expanded: the codex IS the pill
                if (!b.HasBody) continue;
                b.Place(gx, gy, gw, gh);
                if (!b.IsVisible) b.Show();
            }

            // The expanded codex rides the same rect: a game resize re-fits it every tick.
            if (_codex.IsVisible && _rectValid)
                _codex.PinTo(_rectX, _rectY, _rectW, _rectH, PillRect(), coverPill: true);

            if (DateTime.UtcNow >= _nextTopmost)
            {
                _nextTopmost = DateTime.UtcNow.AddSeconds(2);
                // Codex first, pill last: among topmost windows the last assert wins, and the pill
                // must stay clickable above the expanded codex's corner.
                if (_codex.IsVisible && _codex.Handle != IntPtr.Zero)
                    Native.SetWindowPos(_codex.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                        Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                foreach (HudBlockWindow b in _blocks)
                    if (b.Handle != IntPtr.Zero && b.HasBody)
                        Native.SetWindowPos(b.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            }
        }
    }
}
