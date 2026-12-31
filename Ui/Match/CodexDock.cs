using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using LuguanWang.Data;
using LuguanWang.Interop;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace LuguanWang.Ui.Match
{
    // The folded badge and the open panel share a dock. All desktop positions are
    // physical pixels. Only lengths local to one monitor are converted to DIPs.
    internal sealed class CodexDock
    {
        public Rectangle GameArea { get; set; }
        private bool _dragging;
        private const uint NoZOrder = 0x0004;

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(Native.POINT pt, uint flags);
        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

        private static double Scale(Screen screen)
        {
            var b = screen.Bounds;
            var handle = MonitorFromPoint(new Native.POINT { X = b.Left + b.Width / 2, Y = b.Top + b.Height / 2 }, 2);
            return GetDpiForMonitor(handle, 0, out uint dpi, out _) == 0 && dpi > 0 ? dpi / 96d : 1;
        }

        public void Drag(HudBlockWindow window)
        {
            if (_dragging) return;
            _dragging = true;
            try { window.DragMove(); }
            catch (InvalidOperationException) { return; }
            finally { _dragging = false; }
            var hwnd = new WindowInteropHelper(window).Handle;
            if (Native.GetCursorPos(out var cursor) && Native.GetWindowRect(hwnd, out var rect))
            {
                var start = window.Button.PointToScreen(new System.Windows.Point());
                var end = window.Button.PointToScreen(new System.Windows.Point(window.Button.ActualWidth,window.Button.ActualHeight));
                SaveDrop(new Point(cursor.X, cursor.Y), Rectangle.FromLTRB((int)start.X,(int)start.Y,(int)end.X,(int)end.Y));
                CodexSettings.Save();
            }
            Place(window);
        }

        internal void SaveDrop(Point cursor, Rectangle rect)
        {
            // A tall panel can still overlap the old screen when the user releases
            // its corner on the new one. The pointer decides which display wins.
            var screen = Screen.FromPoint(cursor);
            bool follow = !GameArea.IsEmpty && GameArea.Contains(cursor) && Screen.FromRectangle(GameArea).DeviceName == screen.DeviceName;
            var area = follow ? GameArea : screen.WorkingArea;
            double scale = Scale(screen);
            double left = (rect.Left - area.Left) / scale, right = (area.Right - rect.Right) / scale;
            static double Snap(double distance) => distance <= 16 ? 0 : distance;
            CodexSettings.Dock = new(follow ? null : screen.DeviceName, right < left,
                Snap(Math.Min(left, right)), Snap((rect.Top - area.Top) / scale));
        }

        public void Place(HudBlockWindow window)
        {
            if (_dragging) return;
            var anchor = CodexSettings.Dock;
            var pinned = anchor?.Display == null ? null : Screen.AllScreens.FirstOrDefault(s => s.DeviceName == anchor.Display);
            var area = pinned?.WorkingArea ?? (GameArea.IsEmpty ? Screen.PrimaryScreen.WorkingArea : GameArea);
            if (area.Width <= 0 || area.Height <= 0) return;
            var screen = pinned ?? Screen.FromRectangle(area);
            double scale = Scale(screen);
            int Px(double dips) => (int)Math.Round(dips * scale);
            if (pinned == null && anchor?.Display != null) anchor = null; // temporary fallback on unplug
            if (anchor == null && CodexSettings.TryGetHudPosition("pill", out var savedX, out var savedY))
                anchor = new(null, false, savedX, savedY);
            anchor ??= new(null, true, 8, 8);

            var hwnd = new WindowInteropHelper(window).EnsureHandle();
            // SizeToContent rounds outward. Measure even before the badge's first Show,
            // when ActualWidth is still zero and its HWND has the desktop's default size.
            var badge = window.Button;
            badge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            int bw = Math.Clamp((int)Math.Ceiling(badge.DesiredSize.Width*scale),1,area.Width);
            int bh = Math.Clamp((int)Math.Ceiling(badge.DesiredSize.Height*scale),1,area.Height);
            int top = Math.Clamp(Px(anchor.Top),0,area.Height-bh);
            int inset = Math.Clamp(Px(anchor.Inset),0,area.Width-bw);
            int left = anchor.Right ? area.Width-bw-inset : inset;
            bool expanded = window.Expanded;
            int width=bw, height=bh, minHeight=bh;
            if (expanded)
            {
                width = Math.Clamp(Px(300),bw,area.Width);
                int x = Math.Clamp(anchor.Right ? left+bw-width : left,0,area.Width-width);
                int below=area.Height-top-bh;
                bool down=below>=top;
                int ph=Math.Max(1,Math.Max(top,below));
                window.LayoutCodex(new Rect(left/scale,top/scale,bw/scale,bh/scale),
                    new Rect(x/scale,down ? (top+bh)/scale : 0,width/scale,ph/scale));
                height=ph+bh;
                left=x;
                if (!down) top=0;
            }
            left+=area.Left;
            top+=area.Top;
            if (Native.GetWindowRect(hwnd, out var old) && old.Left == left && old.Top == top &&
                (!expanded || (old.Right - left == width && old.Bottom - top == height))) return;
            // On a DPI transition WPF resizes the HWND itself. Supplying the new
            // pixel size in that same move would apply the destination scale twice.
            bool changingDpi = Native.GetDpiForWindow(hwnd) != Math.Round(scale * 96);
            Native.SetWindowPos(hwnd, IntPtr.Zero, left, top, width, height,
                Native.SWP_NOACTIVATE | NoZOrder | (expanded && !changingDpi ? 0 : Native.SWP_NOSIZE));
            // A saved secondary-monitor anchor can become invalid after Windows changes
            // monitor DPI/layout. Keep the dock reachable even when that display still exists
            // but the saved HWND coordinates no longer land inside its work area.
            if (!Native.GetWindowRect(hwnd, out var placed) ||
                placed.Right < area.Left + Math.Min(24, width) ||
                placed.Left > area.Right - Math.Min(24, width) ||
                placed.Bottom < area.Top + Math.Min(24, minHeight) ||
                placed.Top > area.Bottom - Math.Min(24, minHeight))
            {
                var primary = Screen.PrimaryScreen;
                if (primary != null)
                {
                    var home = primary.WorkingArea;
                    var homeScale = Scale(primary);
                    int homeWidth = Math.Clamp(expanded ? (int)Math.Round(300 * homeScale) : width, 1, home.Width);
                    int homeHeight = Math.Clamp(expanded ? (int)Math.Round(240 * homeScale) : minHeight, 1, home.Height);
                    int homeLeft = home.Right - homeWidth - (int)Math.Round(12 * homeScale);
                    int homeTop = home.Top + (int)Math.Round(12 * homeScale);
                    homeLeft = Math.Clamp(homeLeft, home.Left, home.Right - homeWidth);
                    homeTop = Math.Clamp(homeTop, home.Top, home.Bottom - homeHeight);
                    Native.SetWindowPos(hwnd, IntPtr.Zero, homeLeft, homeTop, homeWidth, homeHeight,
                        Native.SWP_NOACTIVATE | NoZOrder | Native.SWP_SHOWWINDOW |
                        (expanded ? 0 : Native.SWP_NOSIZE));
                    if (anchor?.Display != primary.DeviceName || anchor.Inset > 24 || anchor.Top > 24)
                    {
                        CodexSettings.Dock = new(primary.DeviceName, true, 12, 12);
                        CodexSettings.SetHudPosition("pill", 8, 8);
                        CodexSettings.Save();
                    }
                }
            }
        }
    }
}
