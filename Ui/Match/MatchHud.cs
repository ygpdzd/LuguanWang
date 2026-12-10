using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Media3D;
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
        public enum Seat { Left, TopLeft, BottomLeft, TopCenter, TopRight, BottomRight }

        private readonly Seat _seat;
        private readonly string _positionKey;
        private readonly Border _surface;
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
            CodexSettings.Load();
            if (!string.IsNullOrEmpty(_positionKey)
                && CodexSettings.TryGetHudPosition(_positionKey, out double savedX, out double savedY))
            {
                _offX = savedX;
                _offY = savedY;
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
                ? new Border { Background = Brushes.Transparent, Padding = new Thickness(4), Child = body }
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

        public void SetBody(FrameworkElement body)
        {
            _surface.Child = body;
            if (body == null && IsVisible) Hide();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Handle = new WindowInteropHelper(this).Handle;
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
            if (double.IsNaN(_offX) && ActualWidth > 10)
            {
                double w = ActualWidth, h = ActualHeight;
                switch (_seat)
                {
                    case Seat.Left: _offX = 8; _offY = Math.Max(8, (gh - h) / 2); break;
                    case Seat.TopLeft: _offX = 8; _offY = 8; break;
                    case Seat.BottomLeft: _offX = 8; _offY = Math.Max(8, gh - h - 8); break;
                    case Seat.TopCenter: _offX = Math.Max(8, (gw - w) / 2); _offY = 6; break;
                    case Seat.TopRight: _offX = Math.Max(8, gw - w - 8); _offY = 8; break;
                    case Seat.BottomRight: _offX = Math.Max(8, gw - w - 8); _offY = Math.Max(8, gh - h - 8); break;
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
                CodexSettings.SetHudPosition(_positionKey, _offX, _offY);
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
        private readonly HudBlockWindow _heroes, _score, _stats, _effects, _pill;
        private readonly HudBlockWindow[] _blocks;
        private readonly DispatcherTimer _follow;
        private MatchWatcher _watcher;
        private string _headerKey = "";
        private string _disconnectLabel = "一键拔线";
        private DispatcherTimer _disconnectStatusTimer;
        private DateTime _lostForegroundAt = DateTime.MinValue;
        private DateTime _nextTopmost = DateTime.MinValue;
        private IntPtr _game;
        private double _rectX, _rectY, _rectW, _rectH;   // the game rect, remembered for the codex pin
        private bool _rectValid;
        private int _disconnecting;
        private const int DisconnectDelaySeconds = 1;

        /// <summary>True while a synthetic match drives the codex (--fake-match): the live
        /// reader's reports are ignored, and the blocks stay out of the way.</summary>
        public bool UseFake;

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
            _heroes = new HudBlockWindow(HudBlockWindow.Seat.Left, null, "本局玩家 · 点英雄看图鉴", positionKey: "heroes");
            _score = new HudBlockWindow(HudBlockWindow.Seat.BottomLeft, null, "你的名次", positionKey: "score");
            // The disconnect control lives in this block; its default is deliberately top-left.
            _stats = new HudBlockWindow(HudBlockWindow.Seat.TopLeft, null, "对局数值 · 点法强/宝石/元素跳转图鉴", positionKey: "stats");
            _effects = new HudBlockWindow(HudBlockWindow.Seat.TopCenter, null, "对局效果 · 法强/鲜血宝石/元素", positionKey: "effects");
            _pill = new HudBlockWindow(HudBlockWindow.Seat.TopRight, BuildPill(), "打开/拖动图鉴", bare: true, positionKey: "pill");
            _pill.ClickAction = () => OpenCodex();   // press-release clicks, press-move drags
            _pill.ShowInTaskbar = true;   // the one always-present surface: an anchor in the taskbar
            _blocks = new[] { _heroes, _score, _stats, _effects, _pill };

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
            menu.Items.Add("打开图鉴", null, (s, e) => OpenCodex());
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
            string key = state?.HeaderKey() ?? "";
            if (key == _headerKey) return;
            _headerKey = key;
            RebuildHeroes(state);
            RebuildScore(state);
            RebuildStats(state);
            RebuildEffects(state);
        }

        /// <summary>The lobby strip: one vertical column down the board's left blank area, each
        /// seat a compact row — hero portrait, tier shield, name — and under a player who has
        /// fought us, the board they brought. A click on any card opens the codex's sheet for it.</summary>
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
                    tile.Activate += t => OpenCodex(null, t.Card.Name);
                    tile.ToolTip = hero.Name + "　—　点击看英雄图鉴";
                    line.Children.Add(tile);
                    Dispatcher.CurrentDispatcher.BeginInvoke(
                        new Action(() => tile.Load()), DispatcherPriority.Background);
                }
                else
                {
                    line.Children.Add(new Border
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
                        ToolTip = "未知英雄 " + (p.HeroCardId ?? "")
                    });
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

                if (m.LastBoards.TryGetValue(p.PlayerId, out var board) && board.Count > 0)
                {
                    var minis = new WrapPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Margin = new Thickness(0, 3, 0, 0),
                        MaxWidth = 116
                    };
                    foreach (var mn in board.Take(5))
                    {
                        Card card = Resolve(mn.CardId);
                        if (card == null) continue;
                        var mini = new CardTile(card, _art, 22);
                        mini.Activate += t => OpenCodex(null, t.Card.Name);
                        mini.ToolTip = card.Name + (mn.Golden ? "（金色）" : "") + $"　{mn.Attack}/{mn.Health}";
                        minis.Children.Add(mini);
                        Dispatcher.CurrentDispatcher.BeginInvoke(
                            new Action(() => mini.Load()), DispatcherPriority.Background);
                    }
                    if (minis.Children.Count > 0) seat.Children.Add(minis);
                }

                col.Children.Add(seat);
            }
            _heroes.SetBody(col);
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
                if (live.GoldNextTurn != 0)
                    row.Children.Add(Chip("下回合 +" + live.GoldNextTurn + " 金", null));
                if (live.Gold > 0)
                    row.Children.Add(Chip(live.Gold + "/" + (live.MaxGold > 0 ? live.MaxGold : 10) + " 金", null));
            }
            row.Children.Add(Chip("我的战绩", () => StatsWindow.ShowFor(_panel)));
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
                var result = await Task.Run(() => HearthstoneDisconnect.Disconnect());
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
            if (m is not { Live: true })
            {
                _effects.SetBody(null);
                return;
            }
            var row = new WrapPanel { Orientation = Orientation.Horizontal, MaxWidth = 620 };
            row.Children.Add(Chip($"法强 +{m.SpellAttack}/+{m.SpellHealth}", () => OpenCodex("tavernspell")));
            row.Children.Add(Chip("宝石 +" + (1 + m.GemAttack) + "/+" + (1 + m.GemHealth), () => OpenCodex("Quilboar", tribe: true)));
            row.Children.Add(Chip($"元素 +{m.ElementalAttack}/+{m.ElementalHealth}", () => OpenCodex("Elemental", tribe: true)));
            _effects.SetBody(row);
        }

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
