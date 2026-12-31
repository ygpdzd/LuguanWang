using System;
using System.Collections.Generic;
using System.Diagnostics;
using LuguanWang.Interop;

namespace LuguanWang.Overlay
{
    /// <summary>
    /// Finds the game's window and keeps the handle warm.
    ///
    /// Scanning every frame would cost more than the overlay itself, so the scan is throttled to
    /// once a second and only re-runs when the handle we hold stops being a window. Names are
    /// matched on the process, not the title: Hearthstone's title changes with the patch and the
    /// locale, its exe name does not. When a process runs several top-level windows (the game plus
    /// a launcher or a crash reporter) the largest client area wins — that is the one with the
    /// board on it.
    /// </summary>
    internal sealed class GameLocator
    {
        private readonly string[] _processNames;
        private readonly Dictionary<uint, string> _names = new Dictionary<uint, string>();
        private IntPtr _current;
        private DateTime _nextScan = DateTime.MinValue;
        private readonly TimeSpan _scanInterval = TimeSpan.FromSeconds(1);

        public GameLocator(params string[] processNames)
        {
            _processNames = processNames;
        }

        /// <summary>Zero when the game is not running. Never throws.</summary>
        public IntPtr Current
        {
            get
            {
                if (_current != IntPtr.Zero && !IsAlive(_current))
                {
                    _current = IntPtr.Zero;
                    _nextScan = DateTime.UtcNow;   // rescan at once: a game restart should not wait a second
                }
                if (DateTime.UtcNow >= _nextScan)
                {
                    _nextScan = DateTime.UtcNow + _scanInterval;
                    _current = Scan();
                    if (_current != IntPtr.Zero) _names.Clear();   // stale pids after a restart
                }
                return _current;
            }
        }

        // Window rectangles use physical pixels, independent of each monitor's DPI.
        // Ignore invisible resize borders where maximized windows meet.
        internal static bool Separate(Native.RECT game, Native.RECT other) =>
            Math.Min(game.Right,other.Right)-Math.Max(game.Left,other.Left)<=12 ||
            Math.Min(game.Bottom,other.Bottom)-Math.Max(game.Top,other.Top)<=12;

        internal static bool Uncovered(IntPtr game, IntPtr foreground) =>
            foreground==IntPtr.Zero || !Native.IsWindowVisible(foreground) || Native.IsIconic(foreground) ||
            (Native.GetWindowRect(game,out var a) && Native.GetWindowRect(foreground,out var b) && Separate(a,b));

        private static bool IsAlive(IntPtr hwnd) => Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd);

        private IntPtr Scan()
        {
            IntPtr best = IntPtr.Zero;
            long bestArea = 0;

            Native.EnumWindows((hwnd, _) =>
            {
                if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd)) return true;
                Native.GetWindowThreadProcessId(hwnd, out uint pid);
                if (!Matches(pid)) return true;
                if (!Native.GetClientRect(hwnd, out var rc)) return true;

                long area = (long)(rc.Right - rc.Left) * (rc.Bottom - rc.Top);
                if (area <= 0) return true;
                if (area > bestArea) { bestArea = area; best = hwnd; }
                return true;
            }, IntPtr.Zero);

            return best;
        }

        private bool Matches(uint pid)
        {
            string name;
            if (!_names.TryGetValue(pid, out name))
            {
                try
                {
                    // ProcessName is the filename without ".exe"; a process may exit between the
                    // enumeration and this call, hence the catch rather than a null check.
                    name = Process.GetProcessById((int)pid).ProcessName;
                }
                catch { name = string.Empty; }
                _names[pid] = name;
            }
            foreach (var wanted in _processNames)
                if (string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
