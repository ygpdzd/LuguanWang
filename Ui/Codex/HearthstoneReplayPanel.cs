using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using LuguanWang.Game;

namespace LuguanWang.Ui.Codex
{
    /// <summary>Controls a Watcher replay and hosts the actual Hearthstone client window in the control center.</summary>
    internal sealed class HearthstoneReplayPanel : UserControl
    {
        private readonly string _id;
        private readonly ReplayGameHost _host = new ReplayGameHost();
        private readonly TextBlock _status = new TextBlock { FontSize = 11, Foreground = Skin.Muted,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 6) };
        private readonly Slider _timeline = new Slider { Minimum = 0, Maximum = 1, IsSnapToTickEnabled = true,
            TickFrequency = 1, Margin = new Thickness(0, 4, 0, 5) };
        private readonly DispatcherTimer _poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private readonly DispatcherTimer _seekDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        private bool _started;
        private bool _updating;

        internal HearthstoneReplayPanel(string id, Action back)
        {
            _id = id;
            var root = new StackPanel();
            var top = new DockPanel { Margin = new Thickness(0, 8, 0, 8) };
            var returnButton = Chip("← 返回战绩", () => { back(); return Task.CompletedTask; });
            DockPanel.SetDock(returnButton, Dock.Left); top.Children.Add(returnButton);
            top.Children.Add(new TextBlock { Text = "原版游戏回放", FontSize = 15, FontWeight = FontWeights.SemiBold,
                Foreground = Skin.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
            root.Children.Add(top);
            var surface = new Border { Height = 390, Background = Brushes.Black, CornerRadius = new CornerRadius(8),
                ClipToBounds = true, Child = _host };
            root.Children.Add(surface);
            root.Children.Add(_status);
            root.Children.Add(_timeline);
            _timeline.ValueChanged += (s, e) =>
            {
                if (_updating || !_started) return;
                _seekDebounce.Stop(); _seekDebounce.Start();
            };
            _seekDebounce.Tick += async (s, e) =>
            {
                _seekDebounce.Stop();
                await Send("seek " + (int)_timeline.Value, false);
            };
            var controls = new WrapPanel();
            controls.Children.Add(Chip("Ⅱ 暂停", async () => await Send("speed 0")));
            controls.Children.Add(Chip("▶ 继续", async () => await Send("speed 1")));
            controls.Children.Add(Chip("逐步", async () => await Send("step 1")));
            controls.Children.Add(Chip("后退一步", async () => await Send("step -1")));
            controls.Children.Add(Chip("×2", async () => await Send("speed 2")));
            controls.Children.Add(Chip("×4", async () => await Send("speed 4")));
            foreach (Border chip in controls.Children) chip.Margin = new Thickness(0, 0, 7, 7);
            root.Children.Add(controls);
            root.Children.Add(new TextBlock { Text = "画面由炉石客户端绘制；首次使用需安装并启用 HS Replay Watcher 与炉管王回放桥接。",
                FontSize = 10, Foreground = Skin.Muted, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 12) });
            Content = root;
            Loaded += async (s, e) => await Start();
            Unloaded += async (s, e) =>
            {
                _poll.Stop(); _seekDebounce.Stop(); _host.Disarm();
                if (_started) { try { await ReplayWatcher.LeaveAsync(); } catch { } }
            };
            _poll.Tick += async (s, e) => await RefreshStatus();
        }

        private async Task Start()
        {
            if (_started) return;
            _status.Text = "正在请求炉石客户端加载回放…";
            try
            {
                string reply = await ReplayWatcher.StartAsync(_id);
                if (!reply.StartsWith("queued ", StringComparison.Ordinal))
                { _status.Text = "回放未启动：" + reply + "。请确认已登录战网、未在对局中，且桥接插件与 Watcher 已加载。"; return; }
                _started = true;
                _host.Arm();
                _status.Text = "回放已提交给炉石客户端，等待画面出现…";
                _poll.Start();
                await RefreshStatus();
            }
            catch (Exception ex)
            {
                _status.Text = "无法连接炉石回放桥接。请确认桥接插件已安装并重启炉石。(" + ex.Message + ")";
            }
        }

        private async Task RefreshStatus()
        {
            try
            {
                string reply = await ReplayWatcher.ControlAsync("status");
                int total = FieldInt(reply, "total"), step = FieldInt(reply, "step");
                _updating = true;
                _timeline.Maximum = Math.Max(1, total);
                _timeline.Value = Math.Min(_timeline.Maximum, Math.Max(0, step));
                _updating = false;
                _status.Text = _host.HasAttachedWindow
                    ? "炉石客户端回放中 · 记录节点 " + step + " / " + total + " · " + reply
                    : "回放正在加载；等待炉石窗口接入控制中心…";
            }
            catch { _status.Text = "等待本机回放服务器响应…"; }
        }

        private async Task Send(string command, bool showReply = true)
        {
            try
            {
                string reply = await ReplayWatcher.ControlAsync(command);
                if (showReply) _status.Text = reply;
                await RefreshStatus();
            }
            catch (Exception ex) { _status.Text = "回放控制连接失败：" + ex.Message; }
        }

        private static int FieldInt(string text, string key)
        {
            foreach (string field in text.Split(';'))
                if (field.StartsWith(key + "=", StringComparison.Ordinal)
                    && int.TryParse(field.Substring(key.Length + 1).Split(' ')[0], out int value)) return value;
            return 0;
        }

        private static Border Chip(string label, Func<Task> click) => MakeChip(label, async () => await click());
        private static Border MakeChip(string label, Action click)
        {
            var chip = new Border { Background = Skin.SurfaceRaised, CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 7, 0), Cursor = System.Windows.Input.Cursors.Hand,
                Child = new TextBlock { Text = label, FontSize = 11, Foreground = Skin.Text } };
            chip.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); };
            return chip;
        }
    }

    internal sealed class ReplayGameHost : HwndHost
    {
        private IntPtr _host;
        private IntPtr _game;
        private IntPtr _oldParent;
        private IntPtr _oldStyle;
        private bool _armed;
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        private const int GWL_STYLE = -16;
        private const int WS_CHILD = 0x40000000;
        private const int WS_POPUP = unchecked((int)0x80000000);
        private const uint SWP_NOZORDER = 0x0004, SWP_FRAMECHANGED = 0x0020, SWP_SHOWWINDOW = 0x0040;

        internal bool HasAttachedWindow => _game != IntPtr.Zero;

        internal void Arm() { _armed = true; _timer.Tick += Poll; _timer.Start(); }
        internal void Disarm() { _armed = false; _timer.Stop(); RestoreGame(); }

        protected override HandleRef BuildWindowCore(HandleRef hwndParent)
        {
            _host = CreateWindowEx(0, "static", "", WS_CHILD, 0, 0, Math.Max(1, (int)ActualWidth),
                Math.Max(1, (int)ActualHeight), hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            return new HandleRef(this, _host);
        }

        protected override void DestroyWindowCore(HandleRef hwnd)
        {
            Disarm();
            if (_host != IntPtr.Zero) DestroyWindow(_host);
            _host = IntPtr.Zero;
        }

        protected override void OnWindowPositionChanged(Rect rcBoundingBox)
        {
            base.OnWindowPositionChanged(rcBoundingBox);
            if (_game != IntPtr.Zero) SizeGame();
        }

        private void Poll(object sender, EventArgs e)
        {
            if (!_armed || _host == IntPtr.Zero || _game != IntPtr.Zero) return;
            foreach (Process process in Process.GetProcessesByName("Hearthstone"))
                try
                {
                    IntPtr hwnd = process.MainWindowHandle;
                    if (hwnd == IntPtr.Zero || hwnd == _host) continue;
                    _game = hwnd;
                    _oldParent = GetParent(hwnd);
                    _oldStyle = GetWindowLongPtr(hwnd, GWL_STYLE);
                    SetParent(hwnd, _host);
                    int style = unchecked((int)_oldStyle.ToInt64());
                    SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr((style | WS_CHILD) & ~WS_POPUP));
                    SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 1, 1, SWP_NOZORDER | SWP_FRAMECHANGED | SWP_SHOWWINDOW);
                    SizeGame();
                    break;
                }
                catch { _game = IntPtr.Zero; }
        }

        private void SizeGame()
        {
            if (_game == IntPtr.Zero || _host == IntPtr.Zero) return;
            GetClientRect(_host, out RECT rect);
            SetWindowPos(_game, IntPtr.Zero, 0, 0, Math.Max(1, rect.Right - rect.Left),
                Math.Max(1, rect.Bottom - rect.Top), SWP_NOZORDER | SWP_SHOWWINDOW);
        }

        private void RestoreGame()
        {
            if (_game == IntPtr.Zero) return;
            try
            {
                SetParent(_game, _oldParent);
                SetWindowLongPtr(_game, GWL_STYLE, _oldStyle);
                SetWindowPos(_game, IntPtr.Zero, 0, 0, 0, 0,
                    SWP_NOZORDER | SWP_FRAMECHANGED | 0x0001 | 0x0002 | 0x0010);
            }
            catch { }
            _game = IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateWindowEx(int exStyle, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr SetParent(IntPtr child, IntPtr parent);
        [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr64(IntPtr hwnd, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr64(IntPtr hwnd, int index, IntPtr value);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong32(IntPtr hwnd, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong32(IntPtr hwnd, int index, IntPtr value);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        private static IntPtr GetWindowLongPtr(IntPtr hwnd, int index) => IntPtr.Size == 8 ? GetWindowLongPtr64(hwnd, index) : new IntPtr(GetWindowLong32(hwnd, index));
        private static IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value) => IntPtr.Size == 8 ? SetWindowLongPtr64(hwnd, index, value) : new IntPtr(SetWindowLong32(hwnd, index, value));
    }
}
