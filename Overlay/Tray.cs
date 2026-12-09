using System;
using System.Drawing;
using System.Windows.Forms;
using TantrumsOverlay.Diag;

namespace TantrumsOverlay.Overlay
{
    /// <summary>
    /// Tray icon: the overlay's only always-clickable surface.
    ///
    /// A click-through, never-focused window cannot be right-clicked to quit or configured, so the
    /// tray carries everything the hotkeys do plus the exit. NotifyIcon is the one WinForms type
    /// used in this project; WPF has no tray of its own, and the alternative (a Win32 Shell_NotifyIcon
    /// P/Invoke block) is a hundred lines to reproduce what is already here.
    /// </summary>
    internal sealed class Tray : IDisposable
    {
        private readonly NotifyIcon _icon;
        private readonly ToolStripMenuItem _panels;
        private readonly ToolStripMenuItem _interactive;

        public event Action TogglePanels;
        public event Action ToggleInteractive;
        public event Action ToggleAll;
        public event Action Quit;

        public Tray()
        {
            var menu = new ContextMenuStrip { ShowImageMargin = false };

            _panels = new ToolStripMenuItem("面板  (F3)");
            _panels.Click += (s, e) => TogglePanels?.Invoke();

            _interactive = new ToolStripMenuItem("交互模式  (F4)");
            _interactive.Click += (s, e) => ToggleInteractive?.Invoke();

            var all = new ToolStripMenuItem("显示 / 隐藏  (F8)");
            all.Click += (s, e) => ToggleAll?.Invoke();

            var quit = new ToolStripMenuItem("退出");
            quit.Click += (s, e) => Quit?.Invoke();

            menu.Items.Add(_panels);
            menu.Items.Add(_interactive);
            menu.Items.Add(all);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(quit);

            _icon = new NotifyIcon
            {
                Icon = SystemIcons.Application,
                Text = "Tantrums Overlay",
                Visible = true,
                ContextMenuStrip = menu
            };
        }

        /// <summary>Checks follow the real state, so the menu never lies about what is on screen.</summary>
        public void Sync(bool panelsVisible, bool interactive)
        {
            _panels.Checked = panelsVisible;
            _interactive.Checked = interactive;
        }

        public void Balloon(string title, string text)
        {
            try
            {
                _icon.ShowBalloonTip(2500, title, text, ToolTipIcon.Info);
            }
            catch (Exception ex) { Log.Write("tray balloon: " + ex.Message); }
        }

        public void Dispose()
        {
            _icon.Visible = false;
            _icon.Dispose();
        }
    }
}
