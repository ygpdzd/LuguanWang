using System;
using System.Collections.Generic;
using System.Windows.Interop;
using TantrumsOverlay.Diag;
using TantrumsOverlay.Interop;

namespace TantrumsOverlay.Overlay
{
    /// <summary>
    /// Global hotkeys, registered on the overlay's own window handle.
    ///
    /// RegisterHotKey is system-wide and needs a window with a message queue; the overlay already
    /// has one, so no hidden message-only window is needed. MOD_NOREPEAT matters here: a panel that
    /// toggles on key-down repeats is a panel that flickers while the key is held.
    /// </summary>
    internal sealed class Hotkeys : IDisposable
    {
        public const int Panels = 1;
        public const int Interactive = 2;
        public const int Everything = 3;

        public const uint VK_F3 = 0x72;
        public const uint VK_F4 = 0x73;
        public const uint VK_F8 = 0x77;

        private readonly IntPtr _hwnd;
        private readonly HwndSource _source;
        private readonly List<int> _bound = new List<int>();

        public event Action<int> Pressed;

        public Hotkeys(IntPtr hwnd)
        {
            _hwnd = hwnd;
            _source = HwndSource.FromHwnd(hwnd);
            _source?.AddHook(Hook);
        }

        public bool Bind(int id, uint virtualKey)
        {
            if (Native.RegisterHotKey(_hwnd, id, Native.MOD_NOREPEAT, virtualKey))
            {
                _bound.Add(id);
                Log.Write("hotkey " + id + " bound to VK " + virtualKey);
                return true;
            }
            // Taken by another program (or another copy of this one). Worth a line in the log and
            // nothing more: the tray menu does the same job without a keyboard.
            Log.Write("hotkey " + id + " (VK " + virtualKey + ") refused: already registered");
            return false;
        }

        private IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message != Native.WM_HOTKEY) return IntPtr.Zero;
            handled = true;
            try { Pressed?.Invoke(wParam.ToInt32()); } catch (Exception ex) { Log.Write("hotkey handler: " + ex.Message); }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            foreach (var id in _bound) Native.UnregisterHotKey(_hwnd, id);
            _bound.Clear();
            _source?.RemoveHook(Hook);
        }
    }
}
