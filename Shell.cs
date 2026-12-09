using System;
using System.Windows;
using System.Windows.Threading;
using TantrumsOverlay.Diag;
using TantrumsOverlay.Interop;
using TantrumsOverlay.Overlay;
using TantrumsOverlay.Ui;

namespace TantrumsOverlay
{
    /// <summary>
    /// Wires the parts together and owns their lifetime: one window, one set of hotkeys, one tray.
    ///
    /// The window exists before the hotkeys because RegisterHotKey needs its handle, and the handle
    /// exists only after the window is shown — hence <c>Start()</c> before binding.
    /// </summary>
    internal sealed class Shell : IDisposable
    {
        private readonly Application _app;
        private OverlayWindow _window;
        private Hotkeys _hotkeys;
        private Tray _tray;
        private DemoHud _hud;
        private bool _panelsOn = true;

        public Shell(Application app)
        {
            _app = app;
        }

        public void BootLive()
        {
            Log.Write("start " + typeof(Shell).Assembly.GetName().Version + " · " + Environment.OSVersion.VersionString);

            var locator = new GameLocator("Hearthstone", "HearthstoneBeta");
            _hud = new DemoHud();
            _window = new OverlayWindow(locator) { Content = _hud };
            _window.Start();

            _hotkeys = new Hotkeys(_window.Handle);
            _hotkeys.Pressed += OnHotkey;
            _hotkeys.Bind(Hotkeys.Panels, Hotkeys.VK_F3);
            _hotkeys.Bind(Hotkeys.Interactive, Hotkeys.VK_F4);
            _hotkeys.Bind(Hotkeys.Everything, Hotkeys.VK_F8);

            _tray = new Tray();
            _tray.TogglePanels += TogglePanels;
            _tray.ToggleInteractive += ToggleInteractive;
            _tray.ToggleAll += ToggleEverything;
            _tray.Quit += Quit;

            _tray.Sync(_panelsOn, false);

            // First run, with no game: say where the tool went instead of leaving a silent tray icon.
            if (locator.Current == IntPtr.Zero) TellWhereItIs();
        }

        private void TellWhereItIs()
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                _tray.Balloon("Tantrums Overlay 已在托盘",
                    "炉石启动后叠加层会自动出现。F3 面板 · F4 交互 · F8 隐藏");
            };
            timer.Start();
        }

        private void OnHotkey(int id)
        {
            switch (id)
            {
                case Hotkeys.Panels: TogglePanels(); break;
                case Hotkeys.Interactive: ToggleInteractive(); break;
                case Hotkeys.Everything: ToggleEverything(); break;
            }
        }

        private void TogglePanels()
        {
            _panelsOn = !_panelsOn;
            _hud.Visibility = _panelsOn ? Visibility.Visible : Visibility.Collapsed;

            // F3 while hidden means "show me the panels", not "toggle a checkbox nobody can see".
            if (_panelsOn && _window.HiddenByUser) _window.HiddenByUser = false;

            _tray?.Sync(_panelsOn, _window?.Interactive ?? false);
        }

        private void ToggleInteractive()
        {
            if (_window == null) return;
            _window.SetInteractive(!_window.Interactive);
            _tray?.Sync(_panelsOn, _window.Interactive);

            if (_window.Interactive)
                _tray?.Balloon("交互模式", "面板现在可以被点击。再按 F4 回到穿透。");
        }

        private void ToggleEverything()
        {
            if (_window == null) return;
            _window.HiddenByUser = !_window.HiddenByUser;
            _tray?.Sync(_panelsOn, _window.Interactive);
        }

        private void Quit()
        {
            Log.Write("quit from tray");
            Dispose();
            _app.Shutdown();
        }

        public void Dispose()
        {
            _hotkeys?.Dispose();
            _hotkeys = null;

            _tray?.Dispose();
            _tray = null;

            if (_window != null)
            {
                _window.Close();
                _window = null;
            }
        }
    }
}
