using System.Runtime.InteropServices;

namespace CodexInputGuard;

internal static class Native
{
    internal const int KeyHook = 13, MouseHook = 14, Hotkey = 0x0312,
        SessionChange = 0x02B1, ActionMessage = 0x8001;
    internal const int HotkeyId = 91;
    internal delegate nint HookProc(int code, nuint message, nint data);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern nint SetWindowsHookExW(int id, HookProc proc, nint module, uint thread);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    internal static extern nint GetModuleHandle(string? name);
    [DllImport("user32.dll")]
    internal static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")]
    internal static extern nint CallNextHookEx(nint hook, int code, nuint message, nint data);
    [DllImport("user32.dll")]
    internal static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    internal static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]
    internal static extern bool PostMessageW(nint hwnd, int message, nint w, nint l);
    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    internal static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")]
    internal static extern nint GetCapture();
    [DllImport("user32.dll")]
    internal static extern bool LockWorkStation();
    [DllImport("wtsapi32.dll", SetLastError = true)]
    internal static extern bool WTSRegisterSessionNotification(nint hwnd, int flags);
    [DllImport("wtsapi32.dll")]
    internal static extern bool WTSUnRegisterSessionNotification(nint hwnd);
    [DllImport("user32.dll")]
    internal static extern bool DestroyIcon(nint icon);
}
