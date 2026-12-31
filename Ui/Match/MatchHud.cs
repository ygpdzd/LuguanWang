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
    internal sealed partial class HudBlockWindow : Window
    {
        public enum Seat { Left, TopLeft, BottomLeft, LeftBottom, TopCenter, TopWarband, TopRight, BottomRight, Prediction, Effect }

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
        public CodexDock Dock { get; set; }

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
                        : seat is Seat.Effect or Seat.Prediction || positionKey is "history" or "lineup" or "watch" or "pill" ? new Thickness(0) : new Thickness(4),
                    Child = body
                }
                : Skin.Panel(body, padX: 9, padY: 7);
            _surface.MouseLeftButtonDown += TryDrag;
            _surface.MouseMove += DragThreshold;
            _surface.MouseLeftButtonUp += DragOrClick;
            _surface.ContextMenu = BuildMenu();
            if (tip != null) _surface.ToolTip = tip;
            if (positionKey is "lineup" or "watch" or "history" or "pill")
            {
                _host.Children.Add(_surface);
                Content = _host;
            }
            else Content = _surface;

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
            if (FixedSlot is Point slot)
            {
                PlaceFixed(gx, gy, gw, gh, slot);
                return;
            }
            if (Dock != null) { Dock.Place(this); return; }
            if (_positionKey is "history" or "lineup" or "watch")
            {
                PlaceJoined(gx,gy,gw,gh);
                return;
            }
            if (_effectScale != null)
            {
                double scale = Math.Clamp(1.083 * gh / 1080.0, 0.5, 3.0);
                if (Math.Abs(_effectScale.ScaleX - scale) > 0.001)
                    _effectScale.ScaleX = _effectScale.ScaleY = scale;
            }
            bool center = _seat is Seat.Prediction or Seat.TopWarband && !_positionSaved;
            if (center || _seat == Seat.TopWarband) _surface.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (center || (ActualWidth > 10 && double.IsNaN(_offX)))
            {
                double w = center ? _surface.DesiredSize.Width : ActualWidth, h = ActualHeight;
                switch (_seat)
                {
                    case Seat.Left: _offX = 8; _offY = Math.Max(8, (gh - h) / 2); break;
                    case Seat.TopLeft: _offX = 8; _offY = 8; break;
                    case Seat.BottomLeft: _offX = 8; _offY = Math.Max(8, gh - h - 8); break;
                    case Seat.TopCenter: _offX = Math.Max(8, (gw - w) / 2); _offY = 6; break;
                    case Seat.TopWarband: _offX = Math.Max(8, (gw - w) / 2); _offY = 68; break;
                    case Seat.TopRight: _offX = Math.Max(8, gw - w - 8); _offY = _positionKey == "watch" ? 78 : 8; break;
                    case Seat.BottomRight: _offX = Math.Max(8, gw - w - 8); _offY = Math.Max(8, gh - h - 8); break;
                    case Seat.Prediction: _offX = Math.Max(0, (gw - w) / 2); _offY = 6; break;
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

            if (_seat == Seat.TopLeft)
            {
                PlaceAt(gx, gy, gw, gh, double.IsNaN(_offX) ? 8 : _offX, double.IsNaN(_offY) ? 8 : _offY);
                return;
            }
            double clampWidth = _seat == Seat.TopWarband ? _surface.DesiredSize.Width : ActualWidth;
            double left = gx + Math.Min(Math.Max(_offX, -clampWidth + 70), Math.Max(0, gw - 70));
            double top = gy + Math.Min(Math.Max(_offY, 0), Math.Max(0, gh - 40));
            if (Math.Abs(Left - left) > 0.5) Left = left;
            if (Math.Abs(Top - top) > 0.5) Top = top;
        }

        internal Point? FixedSlot { get; set; }
        internal double FixedRowHeight;
        internal Action BeforeExpand;
        internal Size MeasureButton()
        {
            _surface.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return _surface.DesiredSize;
        }

        private void PlaceFixed(double gx, double gy, double gw, double gh, Point slot)
        {
            if (!Expanded) { MoveTo(gx + slot.X, gy + slot.Y); return; }
            var anchor = new Rect(slot, MeasureButton());
            const double margin = 8;
            double available = Math.Max(1, gw - 2 * margin);
            if (_positionKey == "history")
            {
                // Keep the scoreboard in the left margin beside the portrait ladder.
                double lane = MatchHud.PortraitSlotLayout.ReservedLane(gw, gh).Left - margin - 4;
                double width = Math.Min(available, Math.Min(HistoryScoreboard.Width, Math.Max(anchor.Width, lane)));
                bool down = gh - anchor.Bottom >= anchor.Top;
                double room = Math.Max(1, (down ? gh - anchor.Bottom : anchor.Top) - margin);
                double tools = _tools == null ? 0 : Math.Min(58, room - 1);
                if (_details is Viewbox { Child: Border frame } box)
                {
                    frame.Width = Math.Max(124, width);
                    box.Width = width;
                    box.MaxHeight = Math.Max(1, room - tools);
                }
                _details.Measure(new Size(width, Math.Max(1, room - tools)));
                double height = Math.Min(room, _details.DesiredSize.Height + tools);
                Join(anchor, new Rect(slot.X, down ? anchor.Bottom : anchor.Top - height, width, height));
            }
            else
            {
                // Both launchers stay above the drawer, even with different icon heights.
                double top = Math.Max(anchor.Bottom, margin + FixedRowHeight);
                double room = Math.Max(1, gh - top - margin);
                if (Dock != null)
                {
                    double width = Math.Min(available, 300);
                    LayoutCodex(anchor, new Rect(gw - margin - width, top, width, room));
                }
                else
                {
                    double extra = _tools == null ? 0 : 58;
                    _details.Measure(new Size(available, Math.Max(1, room - extra)));
                    double width = Math.Min(available, Math.Max(anchor.Width, _details.DesiredSize.Width));
                    double height = Math.Min(room, _details.DesiredSize.Height + extra);
                    Join(anchor, new Rect(gw - margin - width, top, width, height));
                }
            }
            MoveTo(gx + slot.X - ButtonOffset.X, gy + slot.Y - ButtonOffset.Y);
        }

        private void MoveTo(double x,double y)
        {
            if (Math.Abs(Left-x) > .1) Left=x;
            if (Math.Abs(Top-y) > .1) Top=y;
        }

        /// <summary>Places a fixed game-anchored target at an explicit client-relative point.</summary>
        public void PlaceAt(double gx, double gy, double gw, double gh, double x, double y)
        {
            _gx = gx; _gy = gy; _gw = gw; _gh = gh;
            if (DragHold) return;
            double left = gx + Math.Max(0, Math.Min(x, gw - ActualWidth));
            double top = gy + Math.Max(0, Math.Min(y, gh - ActualHeight));
            if (Math.Abs(Left - left) > 0.5) Left = left;
            if (Math.Abs(Top - top) > 0.5) Top = top;
        }

        private Point _press;          // where a shared-area press began
        private bool _pressArmed;      // captured, still deciding click vs drag

        private void TryDrag(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;

            if (FixedSlot.HasValue && ClickAction == null) return;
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
                if (d is CardTile || d is ButtonBase || d is TextBoxBase) return;
                if (d is FrameworkElement fe && fe.Cursor == Cursors.Hand) return;
                d = (d is Visual || d is Visual3D)
                    ? (DependencyObject)VisualTreeHelper.GetParent(d)
                    : LogicalTreeHelper.GetParent(d);
            }
            DragHold = true;
            try { DragMove(); } catch { }
            DragHold = false;
            if (!double.IsNaN(_offX))
            {
                _offX = Left - _gx; _offY = Top - _gy;
                SavePosition();
                if (_seat == Seat.LeftBottom) Place(_gx, _gy, _gw, _gh);
            }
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
            DragFromPanel();
        }

        private void DragFromPanel()
        {
            if (FixedSlot.HasValue) return;
            if (Dock != null) { Dock.Drag(this); return; }
            DragHold = true;
            try { DragMove(); } catch { }
            DragHold = false;
            if (!double.IsNaN(_offX))
            {
                _offX = Left + ButtonOffset.X - _gx;
                _offY = Math.Clamp(Top + ButtonOffset.Y - _gy, 0, Math.Max(0, _gh - _surface.ActualHeight));
                SavePosition();
                Place(_gx, _gy, _gw, _gh);
            }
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
    /// The four HUD blocks and everything behind them: one GameLocator, one follow timer, one
    /// MatchWatcher. The blocks split the codex's 对局 mode into the pieces a player glances at
    /// mid-turn — the lobby's heroes (with last boards and codex links), the local player's place,
    /// the running counters, and the 图鉴 pill that unfolds the codex over the right column.
    ///
    /// Visibility follows the game the way the HUD overlay's does: the game must own the
    /// foreground (or one of ours must), and after a grace period without it the blocks step
    /// aside. The expanded codex counts as ours, so reading it keeps the blocks up.
    /// </summary>
    internal sealed partial class MatchHud : IDisposable
    {
        private readonly CardStore _store;
        private readonly ArtLoader _art;
        private readonly CodexPanel _panel;
        private readonly CodexDock _dock = new();
        private readonly GameLocator _locator = new GameLocator("Hearthstone", "HearthstoneBeta");
        private readonly List<HudBlockWindow> _heroBadges = new List<HudBlockWindow>();
        private readonly List<Grid> _heroBadgeTargets = new List<Grid>();
        private readonly Border[] _heroPortraitHits = new Border[PortraitSlotLayout.Count];
        private readonly int[] _heroBadgePlayerIds = new int[PortraitSlotLayout.Count];
        private readonly record struct BadgeState(int PlayerId, string Name, int Tier, string Tribe, int Count, bool Dead);
        private readonly BadgeState[] _badgeStates = new BadgeState[PortraitSlotLayout.Count];
        private readonly Dictionary<int, (string Key, FrameworkElement Panel)> _warbandPanelCache = new();
        private string _warmedWarbandArtKey = "";
        private int _hoverWarbandPlayerId;
        private readonly HudBlockWindow _warband, _stats, _pill, _history;
        private readonly List<HudBlockWindow> _blocks;
        private readonly WatchPanel _watchPanel = new();
        private readonly HudBlockWindow _tracking;
        private readonly List<ArtThumb> _pickerArt = new();
        private readonly CombatPredictionHud _prediction;
        private readonly ShopGlowWindow _shopGlow = new();
        private readonly RecruitShortcuts _shortcuts = new();
        private readonly TrackingTargets _targets = new();
        private readonly DispatcherTimer _trackKeys = new() { Interval=TimeSpan.FromMilliseconds(32) };
        private readonly List<ArtThumb> _trackingArt = new();
        private string _trackingKey;
        private readonly HistoryScoreboard _scoreboard = new();
        private string _historyKey;
        private bool _readingHistory, _historyPending, _disposed;
        private readonly System.Collections.Generic.Dictionary<string, HudBlockWindow> _effectWindows =
            new System.Collections.Generic.Dictionary<string, HudBlockWindow>(StringComparer.Ordinal);
        private readonly Dictionary<string, FrameworkElement> _effectChips = new(StringComparer.Ordinal);
        private readonly Dictionary<string, TextBlock> _effectValues = new(StringComparer.Ordinal);
        private readonly List<ArtThumb> _effectArt = new();
        private readonly Dictionary<string, int> _effectSlots = new(StringComparer.Ordinal);
        private readonly DispatcherTimer _follow;
        private MatchWatcher _watcher;
        private string _headerKey = "";
        private readonly ReconnectGuard _reconnect = new();
        private string _disconnectLabel = "等待对局";
        private int _selectedWarbandPlayerId;
        private MatchState _currentMatch;
        private DateTime _lostForegroundAt = DateTime.MinValue;
        private DateTime _nextTopmost = DateTime.MinValue;
        private IntPtr _game;
        private double _rectX, _rectY, _rectW, _rectH;   // the game rect, remembered for the codex pin
        private bool _rectValid;
        private bool _socialHidden;

        private void HideForSocial()
        {
            _rectValid = false;
            _panel.HideGhost();
            _watchPanel.Follow(Rect.Empty, false);
            if (_targets.IsVisible) _targets.Hide();
            if (_shopGlow.IsVisible) _shopGlow.Hide();
            foreach (var block in _blocks)
                if (block.IsVisible) block.Hide();
        }
        private int _disconnecting;
        private bool _historyCollapsed;
        private FrameworkElement _historyPreview;

        /// <summary>True while a synthetic match drives the codex (--fake-match): the live
        /// reader's reports are ignored, and the blocks stay out of the way.</summary>
        public bool UseFake;
        public bool DemoShowWarband;

        /// <summary>Demo mode (--demo, always with a fake match): no game needed. The blocks sit
        /// on the desktop's work area as if it were the game's client rect, fed the fake state, so
        /// the layout can be checked — and screenshotted — without a match running.</summary>
        public bool Demo;
        /// <summary>Desktop-only watch room test. The work area acts as the game surface and
        /// keyboard polling is enabled without a Hearthstone process.</summary>
        public bool WatchDemo;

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
            _watchPanel.Cards=store;
            _watchPanel.Portrait=LineupPortrait;

            // Each rank slot gets its own click target so it can follow the game's measured,
            // perspective-staggered portrait position rather than an evenly spaced list.
            for (int i = 0; i < PortraitSlotLayout.Count; i++)
            {
                _heroBadges.Add(new HudBlockWindow(HudBlockWindow.Seat.Left, null, null, bare: true));
                _heroBadgeTargets.Add(null);
                _heroPortraitHits[i] = null;
            }
            _warband = new HudBlockWindow(HudBlockWindow.Seat.TopWarband, null, null, bare: true, positionKey: "warband");
            _history = new HudBlockWindow(HudBlockWindow.Seat.LeftBottom, BuildHistoryPill(), null, bare: true, positionKey: "history");
            _history.ClickAction = () => SetHistoryCollapsed(!_historyCollapsed);
            // The disconnect control lives in this block; its default is deliberately top-left.
            _stats = new HudBlockWindow(HudBlockWindow.Seat.TopLeft, null, "对局信息 · 可拖动", positionKey: "stats");
            _pill = new HudBlockWindow(HudBlockWindow.Seat.TopRight, BuildPill(), "单击展开或收起，按住拖动图鉴", bare: true, positionKey: "pill");
            _pill.Dock = _dock;
            _pill.PreviewKeyDown += (_,e) =>
            {
                if (!_pill.Expanded || e.Key != Key.Escape) return;
                if (!_panel.DismissOverlay()) CloseCodex();
                e.Handled = true;
            };
            _pill.ClickAction = () => OpenCodex();   // press-release clicks, press-move drags
            _tracking = new HudBlockWindow(HudBlockWindow.Seat.BottomRight, null, null,
                bare: true, positionKey: "lineup");
            _tracking.ClickAction = () => Picker(!_picker);
            CodexSettings.TrackingChanged += RefreshTracking;
            BuildLibrary.Changed += RefreshTracking;
            CodexSettings.DisconnectVisibilityChanged += OnDisconnectVisibilityChanged;
            _store.CardsChanged += OnCardsChanged;
            _blocks = new List<HudBlockWindow> { _warband, _stats, _pill, _tracking, _history };
            _prediction = new CombatPredictionHud(store);
            _blocks.Add(_prediction.Window);
            _blocks.Add(_watchPanel.Window);
            _blocks.AddRange(_heroBadges);
            foreach (var button in new[] { _history, _tracking, _pill, _watchPanel.Window })
                button.BeforeExpand = () => CloseOtherDrawers(button);


            _follow = new DispatcherTimer(DispatcherPriority.Background)
                { Interval = TimeSpan.FromMilliseconds(300) };
            _follow.Tick += (s, e) => Follow();
            _trackKeys.Tick += (_,_) =>
            {
                bool social = !Demo && _watcher?.SocialUiOpen == true;
                if (_socialHidden != social)
                {
                    _socialHidden = social;
                    if (social) HideForSocial();
                    else Follow();
                }
                _watchPanel.PollKeys(!social && _rectValid && (WatchDemo || _game!=IntPtr.Zero) &&
                    !_pill.Expanded && (WatchDemo || GameIsForeground()),
                    WatchDemo ? _currentMatch : _watcher?.ReducedLoad==true ? null : _watcher?.TrackingState);
                var state = _watcher?.TrackingState;
                _shortcuts.Poll(_game, !Demo && !social && _rectValid && !_pill.Expanded &&
                    !_watchPanel.Picking && _watcher is { ReducedLoad:false, ClientHung:false } &&
                    Environment.TickCount64 - System.Threading.Interlocked.Read(ref _watcher.TrackingSampleAt)<1500
                    ? state : null);
                if (TrackingTargets.Active || _targets.Pending || _targets.IsVisible)
                {
                    bool visible=!social && _rectValid && _game!=IntPtr.Zero && !_pill.Expanded &&
                        !_watchPanel.Picking && _watcher is { ReducedLoad:false, ClientHung:false } && GameIsForeground();
                    _targets.Poll(visible ? state : null,_watcher,_store,_game);
                }
            };
        }

        private bool GameIsForeground()
        {
            IntPtr fg=Native.GetForegroundWindow();
            if(fg==_game) return true;
            if(fg==IntPtr.Zero || _game==IntPtr.Zero) return false;
            Native.GetWindowThreadProcessId(fg,out uint a);
            Native.GetWindowThreadProcessId(_game,out uint b);
            return a!=0 && a==b;
        }

        public void Start()
        {
            BuildTray();
            // Keep the main actions discoverable while the reader is attaching to Hearthstone.
            RebuildStats(null);
            RebuildEffects(null);
            RefreshTracking();
            _follow.Start();
            _trackKeys.Start();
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
                LuguanWang.Diag.Log.Write, (solo, duos) => Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    _panel.SetRatings(solo, duos);
                    RefreshHistory();
                }), DispatcherPriority.Background), _store);
            _watchPanel.RefreshTarget=_watcher.RequestFreshSample;
            _watcher.Start();
            RefreshHistory();
            Follow();
        }

        public void Dispose()
        {
            _disposed = true;
            _follow.Stop();
            _trackKeys.Stop();
            _shortcuts.Cancel();
            _targets.Close();
            _prediction.Dispose();
            _shopGlow.Close();
            _watcher?.Dispose();
            _watchPanel.Dispose();
            foreach (var thumb in _effectArt) thumb.Unload();
            CodexSettings.TrackingChanged -= RefreshTracking;
            BuildLibrary.Changed -= RefreshTracking;
            CodexSettings.DisconnectVisibilityChanged -= OnDisconnectVisibilityChanged;
            _store.CardsChanged -= OnCardsChanged;
            foreach (var thumb in _trackingArt.Concat(_pickerArt)) thumb.Unload();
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
            _watchPanel.Update(state);
            if (state is { Live: true, Combat: true } && _currentMatch is { Live: true, Combat: false })
            {
                _selectedWarbandPlayerId = 0;
                if (_historyPreview == null) _warband.SetBody(null);
            }
            // The recorder finalizes before publishing the end of a game. Ordinary
            // changes to gold, shop offers or the board cannot add a finished game.
            bool matchChanged = (_currentMatch?.Live == true) != (state?.Live == true);
            // On reconnect, the first lobby poll may precede the recorder's local hero.
            // Re-check once the continuation file can actually identify the player.
            static bool HasLocalHero(MatchState s) => s?.LocalPlayerId > 0 && s.Players.Any(p =>
                p.Local && p.PlayerId == s.LocalPlayerId && !string.IsNullOrEmpty(p.HeroCardId) && p.HeroCardId != "?");
            bool rejoined = state?.Turn > 1 && HasLocalHero(state) && !HasLocalHero(_currentMatch);
            if (state?.Spectating == true && _currentMatch?.Spectating != true) _reconnect.CancelPending();
            _currentMatch = state;
            if (_watcher?.ReducedLoad != true) _prediction.Update(state);
            RefreshTracking();
            if (matchChanged || rejoined) RefreshHistory();
            if (state is not { Live: true, Combat: false }) _shopGlow.Hide();
            if (_watcher?.ReducedLoad != true) WarmWarbandArt(state);
            if (state is not { Live: true })
            {
                _warbandPanelCache.Clear();
                _warmedWarbandArtKey = "";
            }
            if (state is not { Live: true } && _selectedWarbandPlayerId != 0)
            {
                _selectedWarbandPlayerId = 0;
                _warband.SetBody(null);
            }
            string key = (state?.Spectating == true ? "watch:" : "") + state?.HeaderKey();
            if (key == _headerKey) return;
            _headerKey = key;
            RebuildHeroes(state);
            RebuildWarband(state);
            RebuildStats(state);
            RebuildEffects(state);
        }

        private void OnCardsChanged()
        {
            _trackingKey = null;
            RefreshTracking();
            _historyKey = null;
            RefreshHistory();
        }

        private async void RefreshHistory()
        {
            if (_disposed || _historyCollapsed) return;
            if (_readingHistory) { _historyPending = true; return; }
            _readingHistory = true;
            try
            {
                // Start() can run before Application.Run installs the UI context.
                // Enter the dispatcher before awaiting the background reader.
                await Dispatcher.Yield(DispatcherPriority.Background);
                if (_disposed || _historyCollapsed) return;
                string directory = RecordPaths.Games;
                HistoryScoreboard.Snapshot snapshot;
                do
                {
                    _historyPending = false;
                    snapshot = await Task.Run(() => _scoreboard.Read(directory));
                    if (_disposed || _historyCollapsed) return;
                } while (_historyPending);
                string key = snapshot.Key + $"#{_panel.Ratings.Solo}/{_panel.Ratings.Duos}";
                if (key == _historyKey && _history.Expanded) return;
                var body = HistoryScoreboard.Build(snapshot, _store, _art,
                    selection => SettingsWindow.ShowFor(_panel, "history", selection),
                    PreviewHistory, _panel.Ratings.Solo, _panel.Ratings.Duos, out var ratings);
                PreviewHistory(null);
                _history.SetDetails(body, ratings);
                if (_rectValid) _history.Place(_rectX, _rectY, _rectW, _rectH);
                _historyKey = key;
            }
            catch (Exception ex)
            {
                // A failed refresh must leave the last usable scoreboard in place.
                LuguanWang.Diag.Log.Write("history scoreboard: " + ex);
            }
            finally { _readingHistory = false; }
        }

        private void PreviewHistory(FrameworkElement formation)
        {
            if (_historyPreview == formation) return;
            _historyPreview = formation;
            RebuildWarband(_currentMatch);
            if (_rectValid && _history.IsVisible && _warband.HasBody && !_warband.IsVisible)
                _warband.Show();
        }

        private void SetHistoryCollapsed(bool collapsed)
        {
            PreviewHistory(null);
            _historyCollapsed = collapsed;
            _historyKey = null;
            if (collapsed) _history.SetDetails(null);
            else RefreshHistory();
            if (_rectValid) _history.Place(_rectX, _rectY, _rectW, _rectH);
        }

        private void TrackCurrentBoard()
        {
            var match = _watcher?.TrackingState ?? _currentMatch;
            if (match is not { Live:true, Spectating:false, Combat:false, LocalPlayerId:>0,
                RecruitBoard: { Count:>0 and <=7 } }) return;
            var board = match.RecruitBoard.OrderBy(m => m.Position).ToArray();
            if (board.Any(m => string.IsNullOrEmpty(m.CardId))) return;
            var ids = board.Select(m => CombatLog.PrintedId(m.CardId)).ToList();
            if (ids.Any(id => _store.ByExternalId(id) is not { IsMinion:true })) return;
            int mask = board.Select((m,i) => m.Golden ? 1 << i : 0).Sum();
            var prior = BuildLibrary.All().FirstOrDefault(b => b.GoldenMask == mask && b.Cards.SequenceEqual(ids));
            _foldBuild = false;
            if (prior != null) BuildLibrary.SetActive(prior.Id, true);
            else if (!BuildLibrary.Add($"{_store.ByExternalId(ids[0]).Name} · 第{match.Turn}回合", ids, 3, "", mask, true))
                _tray?.ShowBalloonTip(3000, "阵容未保存", "无法写入本地阵容库", System.Windows.Forms.ToolTipIcon.Warning);
        }

        private bool _foldBuild;
        private void RefreshTracking()
        {
            var match = _currentMatch;
            var build = match?.Spectating == true ? null : BuildLibrary.Selected();
            bool recruiting = match is { Live: true, Spectating: false, LocalPlayerId: > 0, Combat: false };
            bool canSave = recruiting && match.RecruitBoard is { Count: > 0 and <= 7 } &&
                match.RecruitBoard.All(m => !string.IsNullOrEmpty(m.CardId) &&
                    _store.ByExternalId(CombatLog.PrintedId(m.CardId)) is { IsMinion:true });
            var items = match is { Live: true, LocalPlayerId: > 0 }
                ? CodexSettings.TrackedMinions.Where(id => build?.Cards.Contains(id) != true).Select(id => (Card: _store.ByExternalId(id),
                    Count: match.ShopMinions.TryGetValue(id, out int count) ? count : 0))
                    .Where(item => item.Card != null).ToArray()
                : Array.Empty<(Card Card, int Count)>();
            string key = string.Join("|", items.Select(item => item.Card.ExternalId + ":" + item.Count));
            key += $"|save:{canSave}";
            bool known = build != null && recruiting && match.RecruitBoard != null;
            var done = build == null ? [] : BuildLibrary.Progress(build, known ? match.RecruitBoard : null);
            if (build != null) key += $"|{build.Id}:{_foldBuild}:{known}:{string.Join(',',done)}:{(recruiting ? match.ShopKey() : "")}";
            if (_picker) key = $"picker:{_mine}:{_pageIndex}:{match?.WallKey()}:{canSave}:{build?.Id}:{_loadingRanks}";
            if (_trackingKey == key) return;
            _trackingKey = key;
            foreach (var art in _pickerArt) art.Unload();
            _pickerArt.Clear();
            if (_picker)
            {
                var list = PickerView(match,build,canSave,out var tabs);
                _tracking.SetDetails(new Border { Child = list, Padding = new Thickness(8,4,8,7) }, tabs);
                return;
            }
            _tracking.SetDetails(null);
            foreach (var art in _trackingArt) art.Unload();
            _trackingArt.Clear();
            var picks = new WrapPanel { MaxWidth = 264 };
            foreach (var (card, count) in items)
            {
                var art = LineupPortrait(card, 36, count > 0 ? Skin.Accent : null);
                _trackingArt.Add(art);
                art.Loaded += (_, _) => art.Load();
                var tile = new Grid { Margin = new Thickness(2), Background = Brushes.Transparent,
                    ToolTip = count > 0 ? $"商店有 {count} 张「{card.Name}」" : $"正在追踪「{card.Name}」" };
                tile.Children.Add(art);
                if (count > 0)
                    tile.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(3, 0, 3, 1), Background = Skin.B(Skin.GoldHot),
                        Child = new TextBlock { Text = count.ToString(), Foreground = Brushes.Black,
                            FontWeight = FontWeights.Bold, FontSize = 11 } });
                var remove = new MenuItem { Header = "取消追踪 " + card.Name };
                remove.Click += (_, _) => CodexSettings.ToggleTracking(card.ExternalId);
                tile.ContextMenu = new ContextMenu();
                tile.ContextMenu.Items.Add(remove);
                picks.Children.Add(tile);
            }
            var panel = new StackPanel();
            if (build == null)
            {
                var strip = new StackPanel { Orientation = Orientation.Horizontal };
                strip.Children.Add(FoldedBadge("阵容", "M7,8 H25 M7,14 H25 M7,20 H18 M5,4 H27 V26 H5 Z"));
                if (items.Length == 0)
                {
                    _tracking.SetBody(strip);
                    return;
                }
                if (items.Length > 0)
                {
                    strip.Children.Add(new Border { Width = 1, Background = Skin.Line, Margin = new Thickness(0,5,6,5) });
                    strip.Children.Add(picks);
                }
                panel.Children.Add(strip);
            }
            else
            {
                var header = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                header.Children.Add(FoldedBadge("阵容", "M7,8 H25 M7,14 H25 M7,20 H18 M5,4 H27 V26 H5 Z"));
                header.Children.Add(new Border { Width = 7, Background = Brushes.Transparent });
                var titleAndCount = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var name = Skin.Label(build.Name, 12, Skin.Accent);
                name.MaxWidth = 205;
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                name.VerticalAlignment = VerticalAlignment.Center;
                titleAndCount.Children.Add(name);
                if (known) titleAndCount.Children.Add(Skin.Label($"  {done.Count(x => x)}/{done.Length}  ", 12, Skin.Gain));
                titleAndCount.Children.Add(Skin.Label("  ›", 14, Skin.Accent));
                header.Children.Add(titleAndCount);
                var toggle = new MenuItem { Header = _foldBuild ? "显示目标" : "隐藏头像" };
                toggle.Click += (_, _) => { _foldBuild = !_foldBuild; RefreshTracking(); };
                panel.ContextMenu = new ContextMenu();
                panel.ContextMenu.Items.Add(toggle);
                panel.Children.Add(header);
                if (!_foldBuild)
                {
                    var row = new WrapPanel { MaxWidth = 294, Margin = new Thickness(0,4,0,0) };
                    for (int i = 0; i < build.Cards.Count; i++)
                    {
                        string id = build.Cards[i];
                        var card = _store.ByExternalId(id);
                        bool offered = !done[i] && recruiting && !match.AlternateShop && match.ShopMinions.ContainsKey(id);
                        var cell = new Grid { Width = 40, Height = 44, Margin = new Thickness(1) };
                        if (card != null)
                        {
                            var portrait = LineupPortrait(card, 38, done[i] ? Skin.Gain : offered ? Skin.Accent : null);
                            portrait.Opacity = done[i] || !known || offered ? 1 : .58;
                            _trackingArt.Add(portrait);
                            portrait.Loaded += (_,_) => portrait.Load();
                            cell.Children.Add(portrait);
                        }
                        else cell.Children.Add(Skin.Label("?", 14, Skin.Muted));
                        var mark = Skin.Label((build.Gold(i) ? "★" : "") + (done[i] ? "✓" : offered ? "可买" : ""), 10,
                            done[i] ? Skin.Gain : Skin.Accent);
                        mark.Background = Skin.HudSurface;
                        mark.VerticalAlignment = VerticalAlignment.Bottom;
                        mark.HorizontalAlignment = HorizontalAlignment.Center;
                        if (mark.Text.Length > 0) cell.Children.Add(mark);
                        row.Children.Add(cell);
                    }
                    panel.Children.Add(row);
                }
            }
            if (build != null && items.Length > 0)
            {
                panel.Children.Add(new Border { Height = 1, Background = Skin.Line, Margin = new Thickness(2,4,2,4) });
                panel.Children.Add(picks);
            }
            _tracking.SetBody(new Border { Child = panel, Cursor = Cursors.Hand, Padding = new Thickness(6, 4, 6, 4),
                CornerRadius = new CornerRadius(10), BorderBrush = Skin.Line, BorderThickness = new Thickness(1), Background = Skin.HudSurface });
        }

        /// <summary>Put only the tier gem and click target beside the game's own leaderboard
        /// portrait. Slot order follows the live standings; pixel positions come from the game's
        /// solo/duos portrait geometry and are scaled to the actual 16:9 render area.</summary>
        private void RebuildHeroes(MatchState m)
        {
            // Keep the existing hit target attached while unrelated counters change.
            // Opponent shifts and DPI changes are handled separately by PlaceHeroBadges.
            for (int slot = 0; slot < _heroBadges.Count; slot++)
            {
                var player = m is { Live: true } ? m.Players.FirstOrDefault(p => p.PortraitSlot == slot) : null;
                if (player == null)
                {
                    if (_heroBadgeTargets[slot] == null) continue;
                    _heroBadges[slot].SetBody(null);
                    _heroBadgeTargets[slot] = null;
                    _heroPortraitHits[slot] = null;
                    _heroBadgePlayerIds[slot] = 0;
                    _badgeStates[slot] = default;
                    continue;
                }
                var badge = new BadgeState(player.PlayerId, player.Name, player.PortraitTier,
                    player.PortraitTribe, player.PortraitTribeCount, player.Dead);
                if (_heroBadgeTargets[slot] != null && _badgeStates[slot] == badge) continue;
                int playerId = player.PlayerId;
                ImageSource tierImage = TierBadges.Icon(player.PortraitTier);

                var overlay = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand };
                overlay.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PortraitSlotLayout.IconColumnWidth) });
                overlay.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PortraitSlotLayout.PortraitHitWidth) });
                var icons = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    Width = PortraitSlotLayout.IconColumnWidth,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false
                };
                if (tierImage != null)
                    icons.Children.Add(new Image
                    {
                        Source = tierImage,
                        Width = PortraitSlotLayout.BadgeWidth,
                        Height = PortraitSlotLayout.BadgeHeight,
                        Stretch = Stretch.Fill
                    });
                string dominantTribe = player.PortraitTribe;
                int tribeCount = player.PortraitTribeCount;
                ImageBrush tribeBrush = Tribes.Icon(dominantTribe);
                if (tribeBrush != null)
                {
                    var tribeLine = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        IsHitTestVisible = false,
                        ToolTip = dominantTribe == Tribes.AllTypes
                            ? "混合种族（并列最多）"
                            : Tribes.Name(dominantTribe) + " × " + tribeCount
                    };
                    tribeLine.Children.Add(new Ellipse
                    {
                        Width = PortraitSlotLayout.TribeIconSize,
                        Height = PortraitSlotLayout.TribeIconSize,
                        Fill = tribeBrush,
                        Margin = new Thickness(0, 1, 1, 0)
                    });
                    if (dominantTribe != Tribes.AllTypes && tribeCount > 0)
                        tribeLine.Children.Add(new TextBlock
                        {
                            Text = tribeCount.ToString(),
                            FontSize = 14,
                            FontWeight = FontWeights.Bold,
                            Foreground = Brushes.White,
                            VerticalAlignment = VerticalAlignment.Center,
                            Effect = new System.Windows.Media.Effects.DropShadowEffect
                                { Color = Colors.Black, BlurRadius = 2, ShadowDepth = 1, Opacity = 1 }
                        });
                    icons.Children.Add(tribeLine);
                }
                overlay.Children.Add(icons);

                // This transparent hit target matches the original portrait rectangle. It lets
                // hover preview and click pin work on the hero portrait itself, not just on the gem.
                var portraitHit = new Border
                {
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand,
                    ToolTip = (player.Name ?? "玩家 " + player.PlayerId) + " · 悬停查看战队，点击固定"
                };
                Grid.SetColumn(portraitHit, 1);
                overlay.Children.Add(portraitHit);
                portraitHit.MouseLeftButtonUp += (sender, args) =>
                {
                    SelectWarband(playerId);
                    args.Handled = true;
                };

                overlay.Opacity = player.Dead ? 0.45 : 1;
                _heroBadgePlayerIds[slot] = playerId;
                _heroBadgeTargets[slot] = overlay;
                _heroPortraitHits[slot] = portraitHit;
                _heroBadges[slot].SetBody(overlay);
                _badgeStates[slot] = badge;
            }
        }

        private void WarmWarbandArt(MatchState m)
        {
            if (m is not { Live: true }) return;
            var ids = m.LastBoards.Values.Concat(m.CurrentFightBoards.Values)
                .SelectMany(board => board)
                .Select(minion => minion.CardId)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                .ToList();
            string key = string.Join("|", ids);
            if (key == _warmedWarbandArtKey || ids.Count == 0) return;
            _warmedWarbandArtKey = key;
            var cards = ids.Select(Resolve).Where(card => card != null).ToList();
            _art.WarmAsync(cards, 64);
        }

        /// <summary>Resolve portrait hover from the desktop cursor against the real overlay
        /// hit rectangles. WPF MouseEnter is unreliable over Hearthstone's renderer and topmost
        /// no-activate windows, so follow Tantrums' polling approach and keep game input intact.</summary>
        private void UpdateHoveredWarband()
        {
            int hovered = 0;
            if (_currentMatch is { Live: true } && Native.GetCursorPos(out var cursor))
            {
                var screen = new Point(cursor.X, cursor.Y);
                for (int i = 0; i < _heroPortraitHits.Length; i++)
                {
                    Border hit = _heroPortraitHits[i];
                    if (hit == null || !_heroBadges[i].IsVisible || _heroBadgePlayerIds[i] <= 0) continue;
                    try
                    {
                        Point topLeft = hit.PointToScreen(new Point(0, 0));
                        Point bottomRight = hit.PointToScreen(new Point(hit.ActualWidth, hit.ActualHeight));
                        if (screen.X >= topLeft.X && screen.X <= bottomRight.X
                            && screen.Y >= topLeft.Y && screen.Y <= bottomRight.Y)
                        {
                            hovered = _heroBadgePlayerIds[i];
                            break;
                        }
                    }
                    catch { }
                }
            }
            if (_hoverWarbandPlayerId == hovered) return;
            _hoverWarbandPlayerId = hovered;
            if (_selectedWarbandPlayerId == 0)
            {
                RebuildWarband(_currentMatch);
                if (_rectValid && _warband.HasBody && !_warband.IsVisible) _warband.Show();
            }
        }

        private static bool TryGetPlayerBoard(MatchState m, int playerId, out List<MinionInfo> board)
        {
            if (m != null && m.LastBoards.TryGetValue(playerId, out board) && board.Count > 0)
                return true;
            board = null;
            return false;
        }

        /// <summary>Follow the game client rect and pin each badge to its standings slot.</summary>
        private void PlaceHeroBadges(double gx, double gy, double gw, double gh)
        {
            if (_currentMatch is not { Live: true }) return;
            double scale = PortraitSlotLayout.Scale(gw, gh);
            for (int slot = 0; slot < _heroBadges.Count; slot++)
            {
                HudBlockWindow window = _heroBadges[slot];
                Grid overlay = _heroBadgeTargets[slot];
                if (!window.HasBody || overlay == null) continue;
                overlay.Width = PortraitSlotLayout.OverlayWidth * scale;
                overlay.Height = PortraitSlotLayout.PortraitHitHeight * scale;
                overlay.ColumnDefinitions[0].Width = new GridLength(PortraitSlotLayout.IconColumnWidth * scale);
                overlay.ColumnDefinitions[1].Width = new GridLength(PortraitSlotLayout.PortraitHitWidth * scale);
                if (overlay.Children.Count > 0 && overlay.Children[0] is StackPanel icons)
                {
                    // Scale the whole column, including the nested tribe icon and count.
                    if (icons.LayoutTransform is not ScaleTransform zoom || zoom.ScaleX != scale)
                        icons.LayoutTransform = new ScaleTransform(scale, scale);
                }
                window.UpdateLayout();
                PlayerInfo player = _currentMatch.Players.FirstOrDefault(p => p.PlayerId == _heroBadgePlayerIds[slot]);
                Point point = PortraitSlotLayout.OverlayOrigin(slot, _currentMatch.Duos,
                    player?.CurrentOpponent == true, gw, gh);
                window.PlaceAt(gx, gy, gw, gh, point.X, point.Y);
            }
        }

        /// <summary>Measured reference positions for the game's portrait ladder. Scaling uses the
        /// centered 16:9 render area, so ultrawide windows retain the game's side margins.</summary>
        internal static class PortraitSlotLayout
        {
            public const int Count = 8;
            private const double ReferenceWidth = 1920, ReferenceHeight = 1080;
            private const double CurrentOpponentShift = 30;
            private const double PortraitTopOffset = -4;
            public const double IconColumnWidth = 38;
            public const double PortraitHitWidth = 90;
            public const double PortraitHitHeight = 84;
            public const double OverlayWidth = IconColumnWidth + PortraitHitWidth;
            public const double BadgeHeight = 35;
            public const double BadgeWidth = BadgeHeight * TierBadges.Aspect;
            public const double TribeIconSize = 20;

            private static readonly double[] SoloTop = { 168, 260, 355, 445, 540, 633, 727, 822 };
            private static readonly double[] DuoTop = { 172, 254, 365, 447, 559, 641, 752, 834 };
            private static readonly double[] SoloLeft = { 255.00, 252.14, 249.29, 246.43, 243.57, 240.71, 237.86, 235.00 };
            private static readonly double[] DuoLeft = { 245.0, 245.0, 242.0, 242.0, 239.0, 239.0, 236.0, 236.0 };

            public static double Scale(double width, double height) =>
                Math.Min(width / ReferenceWidth, height / ReferenceHeight);

            public static Rect ReservedLane(double width, double height)
            {
                double scale = Scale(width, height);
                // The two ladders have monotonically decreasing X and increasing Y.
                var top = OverlayOrigin(0, false, true, width, height);
                var left = OverlayOrigin(Count - 1, false, false, width, height);
                var bottom = OverlayOrigin(Count - 1, true, false, width, height);
                return new Rect(new Point(left.X - 5, top.Y - 5),
                    new Point(top.X + OverlayWidth * scale + 13, bottom.Y + PortraitHitHeight * scale + 13));
            }

            public static Point OverlayOrigin(int slot, bool duos, bool currentOpponent, double width, double height)
            {
                slot = Math.Max(0, Math.Min(Count - 1, slot));
                double scale = Scale(width, height);
                double contentWidth = ReferenceWidth * scale;
                double contentHeight = ReferenceHeight * scale;
                double contentLeft = (width - contentWidth) / 2.0;
                double contentTop = (height - contentHeight) / 2.0;
                double shift = currentOpponent ? CurrentOpponentShift : 0;
                double x = contentLeft + ((duos ? DuoLeft[slot] : SoloLeft[slot]) + shift) * scale;
                double y = contentTop + ((duos ? DuoTop[slot] : SoloTop[slot]) + PortraitTopOffset) * scale;
                // Keep the tribe/tier strip just left of the original portrait hit rectangle.
                return new Point(x - IconColumnWidth * scale - 4, y - 4);
            }
        }

        private void SelectWarband(int playerId)
        {
            _selectedWarbandPlayerId = _selectedWarbandPlayerId == playerId ? 0 : playerId;
            RebuildWarband(_currentMatch);
        }

        private void SetWarbandBody(FrameworkElement body)
        {
            _warband.SetBody(body);
            // Hover runs after the regular placement pass. Measure the replacement
            // before it paints, including cached boards and history previews.
            if (_rectValid) _warband.Place(_rectX, _rectY, _rectW, _rectH);
        }

        /// <summary>The selected rival's last captured board, separate from the lobby portraits.
        /// The on-card gems show the captured numbers; hovering lists only gained effects.</summary>
        private void RebuildWarband(MatchState m)
        {
            if (_historyPreview != null)
            {
                SetWarbandBody(_historyPreview);
                return;
            }
            int shownPlayerId = _selectedWarbandPlayerId != 0 ? _selectedWarbandPlayerId : _hoverWarbandPlayerId;
            if (m is not { Live: true } || shownPlayerId == 0)
            {
                _warband.SetBody(null);
                return;
            }

            PlayerInfo player = m.Players.FirstOrDefault(p => p.PlayerId == shownPlayerId);
            if (player == null)
            {
                _selectedWarbandPlayerId = 0;
                _warband.SetBody(null);
                return;
            }

            string renderKey = WarbandRenderKey(m, player.PlayerId);
            if (_warbandPanelCache.TryGetValue(player.PlayerId, out var cached)
                && cached.Key == renderKey)
            {
                SetWarbandBody(cached.Panel);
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
                _hoverWarbandPlayerId = 0;
                _warband.SetBody(null);
                e.Handled = true;
            };
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            panel.Children.Add(header);

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            bool hasBoard = TryGetPlayerBoard(m, player.PlayerId, out var board);
            if (hasBoard)
            {
                var visibleBoard = board.OrderBy(x => x.Position).ToList();
                if (!visibleBoard.Any(x => x.Deity)) visibleBoard = visibleBoard.Take(7).ToList();
                else if (visibleBoard.Count > 8) visibleBoard = visibleBoard.Take(8).ToList();
                foreach (MinionInfo mn in visibleBoard)
                {
                    Card card = Resolve(mn.CardId);
                    if (card == null) continue;
                    var tile = new BoardTile(card, _art, 90, mn.Attack, mn.Health, mn.Keywords, mn.Golden)
                    {
                        Margin = new Thickness(2, 0, 2, 0),
                        ToolTip = MinionHover.Build(mn, _store)
                    };
                    ToolTipService.SetInitialShowDelay(tile, 200);
                    tile.PreviewMouseLeftButtonDown += (_,e) =>
                    {
                        if (!TrackingTargets.Active) return;
                        CodexSettings.ToggleTracking(CombatLog.PrintedId(mn.CardId));
                        e.Handled=true;
                    };
                    ToolTipService.SetShowDuration(tile, 20000);
                    row.Children.Add(tile);
                    Dispatcher.CurrentDispatcher.BeginInvoke(
                        new Action(tile.Load), DispatcherPriority.Render);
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
            _warbandPanelCache[player.PlayerId] = (renderKey, panel);
            SetWarbandBody(panel);
        }

        private string WarbandRenderKey(MatchState m, int playerId)
        {
            if (!TryGetPlayerBoard(m, playerId, out var board)) return playerId + ":empty";
            return playerId + ":" + string.Join(";", board.OrderBy(minion => minion.Position).Select(minion =>
                minion.CardId + "," + minion.Attack + "," + minion.Health + "," + minion.Golden + "," + minion.Deity + "," + minion.DeityProgress + ","
                + string.Join("+", minion.Keywords) + ","
                + string.Join("+", minion.Buffs.Select(buff => buff.CardId + "/" + buff.SourceCardId
                    + "/" + buff.Attack + "/" + buff.Health))));
        }

        /// <summary>The counters, one chip each, only when the game has a number on them. The three
        /// that answer "what should I buy" jump into the codex drawer that would answer it.</summary>
        private void RebuildStats(MatchState m)
        {
            var row = new WrapPanel { Orientation = Orientation.Horizontal, MaxWidth = 580 };
            if (CodexSettings.ShowDisconnect && m?.Spectating != true)
            {
                bool ready = _disconnectLabel == ReconnectGuard.Ready;
                var button = Chip(ready ? ReconnectGuard.Ready : $"一键拔线 · {_disconnectLabel}",
                    ready ? DisconnectHearthstone : null);
                button.BorderBrush = ready ? Skin.Accent : Skin.LineSoft;
                if (button.Child is TextBlock title)
                {
                    title.FontWeight = FontWeights.SemiBold;
                    title.Foreground = ready ? Skin.Accent : Skin.Muted;
                }
                row.Children.Add(button);
            }
            // The three fixed information buttons share one width.  Measuring their
            // longest label first keeps the row stable when the turn or gold changes.
            var infoButtons = new List<Border>();
            if (m is { Live: true } live)
            {
                if (live.Turn > 0)
                    infoButtons.Add(Chip($"第 {live.Turn} 回合 · {(live.Combat ? "战斗" : "招募")} · {(live.Duos ? "双打" : "单打")}", null));
                if (live.Gold > 0)
                    infoButtons.Add(Chip(live.Gold + "/" + (live.MaxGold > 0 ? live.MaxGold : 10) + " 金", null));
            }
            infoButtons.Add(Chip("我的战绩", () => SettingsWindow.ShowFor(_panel, "history")));
            // Reserve one stable width for the three right hand buttons.  A fixed width avoids
            // the row moving every time the turn text changes from 9 to 10 or the gold counter
            // appears after the first recruit tick.
            const double infoWidth = 148;
            foreach (var button in infoButtons)
            {
                button.Width = infoWidth;
                row.Children.Add(button);
            }
            if (m is { Live: true } current && current.Available.Count > 0)
                row.Children.Add(BuildAvailableTribes(current.Available));
            _stats.SetBody(row);
        }

        private static Border BuildAvailableTribes(IEnumerable<string> available)
        {
            var strip = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 0, 0)
            };
            var names = new List<string>();
            foreach (string key in available.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var icon = Tribes.Icon(key);
                if (icon == null) continue;
                names.Add(Tribes.Name(key));
                strip.Children.Add(new Border
                {
                    Width = 22,
                    Height = 22,
                    Margin = new Thickness(1, 0, 1, 0),
                    CornerRadius = new CornerRadius(11),
                    BorderBrush = Skin.Alpha(Skin.Gold, 0x88),
                    BorderThickness = new Thickness(1),
                    Background = Skin.SurfaceRaised,
                    ToolTip = Tribes.Name(key),
                    Child = new Ellipse { Fill = icon, Margin = new Thickness(2) }
                });
            }
            if (strip.Children.Count == 0) return new Border { Visibility = Visibility.Collapsed };
            return new Border
            {
                Background = Skin.Alpha(Skin.Gold, 0x12),
                BorderBrush = Skin.LineSoft,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(3, 1, 3, 1),
                ToolTip = "本局可用种族：" + string.Join("、", names),
                Child = strip
            };
        }

        private void OnDisconnectVisibilityChanged()
        {
            if (!CodexSettings.ShowDisconnect) _reconnect.CancelPending();
            RebuildStats(_currentMatch);
        }

        private MatchSample CurrentSample()
        {
            var sample = _watcher?.Latest;
            if (sample == null || _game == IntPtr.Zero || Native.GetWindowThreadProcessId(_game, out uint pid) == 0 ||
                pid != sample.Client) return null;
            return _watcher.ClientHung || Native.IsHungAppWindow(_game) ? sample with { Blocked = "炉石无响应" } : sample;
        }

        private void RefreshDisconnect()
        {
            if (_disposed || _watcher == null) return;
            // Probe the window independently: the reader stops publishing samples while hung.
            bool hung = _game != IntPtr.Zero && Native.IsHungAppWindow(_game);
            _watcher.ClientHung = hung;
            var sample = CurrentSample();
            long now = Environment.TickCount64;
            string label = _reconnect.Label(sample, now);
            if (hung) label = "炉石无响应";
            bool pause = hung || _reconnect.Recovering(now);
            if (pause != _watcher.ReducedLoad)
            {
                _watcher.ReducedLoad = pause;
                _prediction.Update(pause ? null : _currentMatch);
                if (!pause) WarmWarbandArt(_currentMatch);
            }
            if (label == _disconnectLabel) return;
            if (label is "炉石无响应" or "重连未恢复" or "已恢复对局" or "状态变化，已取消" or "已淘汰" or "对局已结束")
                Diag.Log.Write("hearthstone reconnect: " + label);
            Diag.Log.Write("disconnect control: " + label + (sample == null
                ? " sample=missing"
                : $" turn={sample.Turn} logTurn={sample.LogTurn} game={sample.Game} scene={sample.Scene} client={sample.Client} blocked={sample.Blocked ?? "none"}"));
            if (label == "重连未恢复")
                _tray?.ShowBalloonTip(4000, "重连未恢复", "暂未读到新的对局，请勿重复拔线。若炉石持续无响应，请重启炉石。",
                    System.Windows.Forms.ToolTipIcon.Warning);
            _disconnectLabel = label;
            RebuildStats(_currentMatch);
        }

        private async void DisconnectHearthstone()
        {
            if (_disposed || _currentMatch?.Spectating == true || !CodexSettings.ShowDisconnect || Demo || UseFake || _watcher == null || Interlocked.Exchange(ref _disconnecting, 1) != 0) return;
            try
            {
                var first = CurrentSample();
                if (!_reconnect.Begin(first, Environment.TickCount64))
                {
                    Diag.Log.Write("hearthstone disconnect: click rejected before confirmation; " +
                        (first == null ? "sample=missing" : $"turn={first.Turn} logTurn={first.LogTurn} blocked={first.Blocked ?? "none"}"));
                    return;
                }
                RefreshDisconnect();
                // Read opening evidence during the existing confirmation interval.
                _watcher.RequestFreshSample();
                // Do not carry a click into a
                // new round, a result screen or a client that has stopped responding.
                await Task.Delay(1250);
                var confirmed = CurrentSample();
                if (_disposed || !_reconnect.Confirm(confirmed, Environment.TickCount64))
                {
                    Diag.Log.Write("hearthstone disconnect: confirmation canceled; " +
                        (confirmed == null ? "sample=missing" : $"turn={confirmed.Turn} logTurn={confirmed.LogTurn} blocked={confirmed.Blocked ?? "none"}"));
                    return;
                }
                RefreshDisconnect();
                // One external operation only. A late reply from a busy in-game
                // plugin used to race the timeout fallback and cause a second request.
                _watchPanel.BeginReconnect(_currentMatch);
                var result = await Task.Run(() => HearthstoneDisconnect.Disconnect());
                if (_disposed) return;
                if (result.Success)
                    Diag.Log.Write("hearthstone disconnect: external request completed; awaiting new match data");
                else
                {
                    _watchPanel.CancelReconnect();
                    _reconnect.Failed(Environment.TickCount64);
                    Diag.Log.Write("hearthstone disconnect failed: " + result.Message);
                    _tray?.ShowBalloonTip(2500, "拔线失败", result.Message, System.Windows.Forms.ToolTipIcon.Warning);
                }
            }
            catch (Exception ex)
            {
                _watchPanel.CancelReconnect();
                _reconnect.Failed(Environment.TickCount64);
                Diag.Log.Write("hearthstone disconnect exception: " + ex);
            }
            finally
            {
                Interlocked.Exchange(ref _disconnecting, 0);
                RefreshDisconnect();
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

        private static Border Chip(string text, Action onClick)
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
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextAlignment = TextAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            };
            if (onClick != null)
            {
                Point start = default;
                chip.MouseLeftButtonDown += (_, e) =>
                {
                    start = e.GetPosition(chip);
                    chip.CaptureMouse();
                    e.Handled = true;
                };
                chip.MouseMove += (_, e) =>
                {
                    if (!chip.IsMouseCaptured) return;
                    var delta = e.GetPosition(chip) - start;
                    if (Math.Abs(delta.X) >= SystemParameters.MinimumHorizontalDragDistance ||
                        Math.Abs(delta.Y) >= SystemParameters.MinimumVerticalDragDistance)
                        chip.ReleaseMouseCapture();
                };
                chip.MouseLeftButtonUp += (_, e) =>
                {
                    if (!chip.IsMouseCaptured) return;
                    chip.ReleaseMouseCapture();
                    e.Handled = true;
                    if (chip.IsVisible && chip.IsMouseOver) onClick();
                };
            }
            return chip;
        }

        internal static FrameworkElement BuildHistoryPill() => FoldedBadge("战绩","M4,27 H31 M8,22 V16 M17,22 V10 M26,22 V4");
        internal static FrameworkElement FoldedBadge(string label,string path)
        {
            var icon = new Path
            {
                Data = Geometry.Parse(path),
                Stroke = Skin.Accent,
                StrokeThickness = 3.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            return BuildEntryBadge(label, icon);
        }

        private static FrameworkElement BuildEntryBadge(string label, FrameworkElement icon)
        {
            var rim = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            rim.GradientStops.Add(new GradientStop(Color.FromRgb(0xF3, 0xDC, 0xAB), 0));
            rim.GradientStops.Add(new GradientStop(Color.FromRgb(0x94, 0x71, 0x42), 0.54));
            rim.GradientStops.Add(new GradientStop(Color.FromRgb(0xD9, 0xB7, 0x78), 1));
            var frame = new Border
            {
                Width = 48, Height = 46, CornerRadius = new CornerRadius(11),
                BorderBrush = rim, BorderThickness = new Thickness(1), Padding = new Thickness(2),
                Background = new LinearGradientBrush(Color.FromArgb(0xF2, 0x32, 0x2B, 0x24),
                    Color.FromArgb(0xEE, 0x13, 0x15, 0x1C), 90),
                Child = new Border
                {
                    CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                    BorderBrush = Skin.Alpha(Skin.Gold, 0x38), Child = icon
                }
            };
            var badge = new StackPanel { Width = 52 };
            badge.Children.Add(frame);
            badge.Children.Add(new TextBlock
            {
                Text = label, FontFamily = Skin.Face, FontSize = 12, FontWeight = FontWeights.SemiBold,
                Foreground = Skin.Accent, HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 0)
            });
            var pill = BuildPillBadge(badge);
            System.Windows.Automation.AutomationProperties.SetName(pill, "展开"+label);
            return pill;
        }

        private FrameworkElement BuildPill()
        {
            var logo = Skin.Logo(32);
            logo.Width = 32;
            logo.Height = 32;
            logo.Stretch = Stretch.Uniform;
            var badge = BuildEntryBadge("图鉴", logo);
            System.Windows.Automation.AutomationProperties.SetName(badge, "展开图鉴");
            return badge;
        }

        private static Border BuildPillBadge(FrameworkElement icon)
        {
            icon.Effect = new System.Windows.Media.Effects.DropShadowEffect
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
                Child = icon
            };
        }

        // The pill stays in place while the codex opens alongside it.
        private void OpenCodex(string tab = null, string detail = null, bool tribe = false)
        {
            if (_pill.Expanded && tab == null && detail == null)
            {
                CloseCodex();
                return;
            }

            if (!_pill.Expanded) _pill.SetDetails(_panel);
            if (!_socialHidden && !_pill.IsVisible) _pill.Show();
            try
            {
                if (tab != null) _panel.ShowTab(tab);
                if (tribe && tab != null) _panel.ShowTribe(tab);
                if (detail != null) _panel.ShowDetailFor(detail);
            }
            catch { }
        }

        private void CloseCodex()
        {
            _panel.HideGhost();
            _pill.SetDetails(null);
        }

        private bool IsFixedHudButton(HudBlockWindow block) =>
            block == _history || block == _tracking || block == _pill || block == _watchPanel.Window ||
            block == _stats || block == _prediction.Window;

        private void CloseOtherDrawers(HudBlockWindow opening)
        {
            if (!CodexSettings.FixedHudLayout) return;
            if (opening != _history && !_historyCollapsed) SetHistoryCollapsed(true);
            if (opening != _tracking && _picker) Picker(false);
            if (opening != _pill && _pill.Expanded) CloseCodex();
            if (opening != _watchPanel.Window && _watchPanel.Window.Expanded) _watchPanel.CollapseFixed();
        }

        internal static (Point History, Point Lineup, Point Book) FixedPositions(
            double width, double height, Size history, Size lineup, Size book)
        {
            double right = width - 8;
            double bookX = Math.Max(8, right - book.Width);
            return (new Point(8, Math.Max(8, (height - history.Height) / 2)),
                new Point(Math.Max(8, bookX - 8 - lineup.Width), 8), new Point(bookX, 8));
        }

        private void PlaceFixedHudButtons(double gx, double gy, double gw, double gh)
        {
            // Also reconcile panels that were already open when switching from free layout.
            var open = new[] { _pill, _tracking, _history, _watchPanel.Window }
                .FirstOrDefault(b => b.HasBody && b.Expanded);
            if (open != null) CloseOtherDrawers(open);
            Size Measure(HudBlockWindow b) => b.HasBody ? b.MeasureButton() : new Size();
            var history = Measure(_history);
            var lineup = Measure(_tracking);
            var book = Measure(_pill);
            var pos = FixedPositions(gw, gh, history, lineup, book);
            var rowHeight = Math.Max(lineup.Height, book.Height);
            void Pin(HudBlockWindow block, Point point)
            {
                if (!block.HasBody) return;
                block.FixedRowHeight = rowHeight;
                block.FixedSlot = point;
                block.Place(gx, gy, gw, gh);
                if (!block.IsVisible) block.Show();
            }
            Pin(_history, pos.History);
            Pin(_tracking, pos.Lineup);
            Pin(_pill, pos.Book);
            var stats = Measure(_stats);
            var watch = Measure(_watchPanel.Window);
            var prediction = Measure(_prediction.Window);
            Pin(_stats, new Point(8, 8));
            double watchX = pos.Lineup.X - watch.Width - 8;
            double left = stats.Width + 16;
            double limit = watchX - prediction.Width - 8;
            if (watchX >= left) Pin(_watchPanel.Window, new Point(watchX, 8));
            else Pin(_watchPanel.Window, new Point(8, 16 + stats.Height));
            if (limit >= left)
                Pin(_prediction.Window, new Point(Math.Clamp((gw - prediction.Width) / 2, left, limit), 8));
            else
                Pin(_prediction.Window, new Point(Math.Max(8, (gw - prediction.Width) / 2),
                    16 + Math.Max(rowHeight, Math.Max(stats.Height, watch.Height)) +
                    (watchX < left ? stats.Height + 8 : 0)));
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
            if (!CodexSettings.FixedHudLayout || (!Demo && _locator.Current == IntPtr.Zero))
                foreach (var block in _blocks) block.FixedSlot = null;
            if (Demo)
            {
                _dock.GameArea = default;
                // No game to follow: the desktop's work area plays the game's client rect, so the
                // four seats still land where they would in a match.
                var wa = SystemParameters.WorkArea;
                _rectX = wa.Left; _rectY = wa.Top; _rectW = wa.Width; _rectH = wa.Height;
                _rectValid = true;
                if (WatchDemo) _watchPanel.Follow(wa,true,VisualTreeHelper.GetDpi(_watchPanel.Window).DpiScaleX);
                foreach (HudBlockWindow b in _blocks)
                {
                    if (!b.HasBody) continue;
                    if (CodexSettings.FixedHudLayout && IsFixedHudButton(b)) continue;
                    if (!_heroBadges.Contains(b)) b.Place(wa.Left, wa.Top, wa.Width, wa.Height);
                    if (!b.IsVisible) b.Show();
                }
                if (CodexSettings.FixedHudLayout) PlaceFixedHudButtons(wa.Left, wa.Top, wa.Width, wa.Height);
                PlaceHeroBadges(wa.Left, wa.Top, wa.Width, wa.Height);
                UpdateHoveredWarband();

                return;
            }

            _game = _locator.Current;
            RefreshDisconnect();
            if (_watcher?.SocialUiOpen == true && _game != IntPtr.Zero)
            {
                HideForSocial();
                return;
            }
            if (_game == IntPtr.Zero || Native.IsIconic(_game) || !Native.IsWindowVisible(_game))
            {
                _rectValid = false;
                _watchPanel.Follow(Rect.Empty,false);
                _dock.GameArea = default;
                _shopGlow.Hide();
                if (Idle)
                {
                    // 非对局模式: no game — the desktop's work area plays the game's client rect
                    // for the 图鉴 pill alone, so the codex is reachable before a match starts.
                    // The match blocks (heroes/stats) have nothing to say out here and hide.
                    var wa = SystemParameters.WorkArea;
                    _rectX = wa.Left; _rectY = wa.Top; _rectW = wa.Width; _rectH = wa.Height;
                    _rectValid = true;
                    foreach (HudBlockWindow b in _blocks)
                    {
                        if (b == _pill)
                        {
                            b.Place(wa.Left, wa.Top, wa.Width, wa.Height);
                            if (!b.IsVisible) b.Show();
                        }
                        else if (b.IsVisible) b.Hide();
                    }

                    if (!_idleLogged && _pill.IsVisible)
                    {
                        _idleLogged = true;
                        LuguanWang.Diag.Log.Write($"idle: pill at ({_pill.Left:0},{_pill.Top:0}) size {_pill.ActualWidth:0}x{_pill.ActualHeight:0}");
                    }
                    _lostForegroundAt = DateTime.MinValue;
                    return;
                }

                foreach (HudBlockWindow b in _blocks) if (b.IsVisible) b.Hide();

                _lostForegroundAt = DateTime.MinValue;
                return;
            }
            if (!Native.GetClientRect(_game, out var rc)) { _watchPanel.Follow(Rect.Empty,false); _rectValid = false; _shopGlow.Hide(); return; }

            var origin = new Native.POINT();
            if (!Native.ClientToScreen(_game, ref origin)) { _rectValid = false; _shopGlow.Hide(); return; }

            _dock.GameArea = new(origin.X, origin.Y, rc.Right - rc.Left, rc.Bottom - rc.Top);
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
            bool gameForeground = GameIsForeground();
            bool ours = _watchPanel.Picking || gameForeground ||
                _blocks.Any(b => fg == b.Handle) || GameLocator.Uncovered(_game,fg);
            _watchPanel.Follow(new Rect(gx,gy,gw,gh),ours,scale);

            bool showShop = ours && !_pill.Expanded && _watcher?.ReducedLoad != true;
            _shopGlow.Update(showShop ? _watcher?.TrackingState : null, gx, gy, gw, gh);
            if (!ours)
            {
                if (_lostForegroundAt == DateTime.MinValue) _lostForegroundAt = DateTime.UtcNow;
                if (DateTime.UtcNow - _lostForegroundAt > TimeSpan.FromMilliseconds(800))
                {
                    foreach (HudBlockWindow b in _blocks) if (b.IsVisible) b.Hide();

                    return;
                }
            }
            else
            {
                _lostForegroundAt = DateTime.MinValue;

            }

            foreach (HudBlockWindow b in _blocks)
            {
                if (!b.HasBody) continue;
                if (CodexSettings.FixedHudLayout && IsFixedHudButton(b)) continue;
                if (!_heroBadges.Contains(b)) b.Place(gx, gy, gw, gh);
                if (!b.IsVisible) b.Show();
            }
            if (CodexSettings.FixedHudLayout) PlaceFixedHudButtons(gx, gy, gw, gh);
            PlaceHeroBadges(gx, gy, gw, gh);
            UpdateHoveredWarband();



            if (DateTime.UtcNow >= _nextTopmost)
            {
                _nextTopmost = DateTime.UtcNow.AddSeconds(2);
                // Reassert only visible windows. SWP_SHOWWINDOW would resurrect the folded badge.
                foreach (HudBlockWindow b in _blocks)
                    if (b.IsVisible && b.Handle != IntPtr.Zero && b.HasBody)
                        Native.SetWindowPos(b.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            }
        }
    }
}
