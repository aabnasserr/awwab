using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Awwab.Services;

/// Ctrl + Alt + A from any program. If another program already owns it, the menu still works.
public sealed class HotKey : IDisposable
{
    private const int Id = 1, WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_NOREPEAT = 0x4000, VK_A = 0x41;
    private static readonly IntPtr HWND_MESSAGE = new(-3);
    private readonly HwndSource _source;

    public HotKey(Action pressed)
    {
        _source = new HwndSource(new HwndSourceParameters("SalahHotKey") { ParentWindow = HWND_MESSAGE, WindowStyle = 0 });
        _source.AddHook((IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if (msg == WM_HOTKEY) { handled = true; pressed(); }
            return IntPtr.Zero;
        });
        RegisterHotKey(_source.Handle, Id, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_A);
    }

    public void Dispose()
    {
        UnregisterHotKey(_source.Handle, Id);
        _source.Dispose();
    }

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
