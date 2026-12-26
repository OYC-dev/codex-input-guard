using System.ComponentModel;
using System.Runtime.InteropServices;

namespace CodexInputGuard;

/// <summary>Runs on the WinForms message loop. Never do disk or hash work inside a hook.</summary>
internal sealed class InputGuard : NativeWindow, IDisposable
{
    private readonly Native.HookProc keyboardProc, mouseProc;
    private readonly System.Windows.Forms.Timer expiry = new() { Interval = 15_000 };
    private InputPolicy policy = new();
    private PowerRequest? sleepRequest, displayRequest;
    private nint keyboard, mouse, scope;
    private bool subscribed, registered, disposed;
    private int generation;
    internal bool Active { get; private set; }
    internal bool SleepPreventionRequested => sleepRequest != null;
    internal bool DisplayRequested => displayRequest != null;
    internal bool ShortcutAvailable => registered;
    private PasswordForm? prompt;

    internal void SetPrompt(PasswordForm? value)
    {
        prompt = value;
        // A new activation is a clean boundary even if a device skipped a key-up event.
        if (value == null) policy.ResetShortcut();
        else policy.PreparePrompt(Native.GetAsyncKeyState);
    }
    internal event Action? LockRequested, PromptRequested, CancelRequested, WindowsLockFailed;
    internal event Action<string>? Stopped;

    internal InputGuard()
    {
        keyboardProc = Keyboard;
        mouseProc = Mouse;
        CreateHandle(new CreateParams { Parent = new nint(-3) }); // HWND_MESSAGE
        expiry.Tick += (_, _) => Stop("15초 시험이 끝났습니다.");
        Register();
    }

    private void Register()
    {
        // MOD_ALT | MOD_CONTROL | MOD_NOREPEAT
        registered = Native.RegisterHotKey(Handle, Native.HotkeyId, 0x4003, (uint)Keys.F9);
    }

    private void Unregister()
    {
        if (registered) Native.UnregisterHotKey(Handle, Native.HotkeyId);
        registered = false;
    }

    internal void Start(bool trial, nint foregroundOnly = 0, bool preventSleep = true, bool preventDisplayOff = true)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (Active) return;
        scope = foregroundOnly;
        ++generation;
        try
        {
            subscribed = Native.WTSRegisterSessionNotification(Handle, 0);
            if (!subscribed) throw new Win32Exception();
            nint module = Native.GetModuleHandle(null);
            keyboard = Native.SetWindowsHookExW(Native.KeyHook, keyboardProc, module, 0);
            if (keyboard == 0) throw new Win32Exception();
            mouse = Native.SetWindowsHookExW(Native.MouseHook, mouseProc, module, 0);
            if (mouse == 0) throw new Win32Exception();
            if (preventSleep) sleepRequest = PowerRequest.TryCreate(PowerRequestType.SystemRequired);
            if (preventDisplayOff) displayRequest = PowerRequest.TryCreate(PowerRequestType.DisplayRequired);
            Unregister();
            policy = InputPolicy.AtStart(Native.GetAsyncKeyState, SystemInformation.MouseButtonsSwapped);
            Active = true;
            if (trial) expiry.Start();
        }
        catch
        {
            Release();
            if (!registered) Register();
            throw;
        }
    }

    private bool Filtering => Active && (scope == 0 || Native.GetForegroundWindow() == scope);

    private nint Keyboard(int code, nuint message, nint data)
    {
        try
        {
            if (code == 0 && Filtering)
            {
                // KBDLLHOOKSTRUCT.vkCode and .flags are DWORDs at offsets 0 and 8 on x86/x64.
                Decision result = policy.Key((Keys)Marshal.ReadInt32(data), message is 0x101 or 0x105,
                    Marshal.ReadInt32(data, 8), prompt?.PasswordFocused == true);
                if (result != Decision.Pass)
                {
                    if (result != Decision.Block &&
                        !Native.PostMessageW(Handle, Native.ActionMessage, (nint)result, generation))
                        FailOpen();
                    return 1;
                }
            }
        }
        catch { FailOpen(); }
        return Native.CallNextHookEx(0, code, message, data);
    }

    private nint Mouse(int code, nuint message, nint data)
    {
        try
        {
            if (code == 0 && Filtering)
            {
                // A topmost dialog can be visible without owning foreground focus.
                // Only its actual native edit control may receive a recovery click.
                int flags = Marshal.ReadInt32(data, 12);
                // Low DWORD of MSLLHOOKSTRUCT.dwExtraInfo, aligned to ULONG_PTR.
                uint extraInfo = unchecked((uint)Marshal.ReadInt32(data, IntPtr.Size == 8 ? 24 : 20));
                nint field = prompt?.UnlockField ?? 0;
                bool needsFocus = field != 0 && !prompt!.PasswordFocused;
                bool onField = false;
                if (field != 0 && message is 0x201 or 0x202)
                {
                    var point = new Point(Marshal.ReadInt32(data), Marshal.ReadInt32(data, 4));
                    onField = Native.WindowFromPoint(point) == field ||
                        (message == 0x202 && Native.GetCapture() == field);
                }
                // The high word of mouseData distinguishes XBUTTON1 from XBUTTON2.
                int xButton = message is 0x20B or 0x20C ? Marshal.ReadInt16(data, 10) : 0;
                if (policy.Mouse(flags, message, needsFocus, onField, extraInfo, field, xButton) == Decision.Block)
                    return 1;
            }
        }
        catch { FailOpen(); }
        return Native.CallNextHookEx(0, code, message, data);
    }

    private void FailOpen()
    {
        // Never let a managed exception cross the unmanaged callback boundary.
        Active = false;
        if (!Native.PostMessageW(Handle, Native.ActionMessage, -1, generation))
            Environment.Exit(1);
    }

    internal static bool CanReleaseForSession(int change) => change == 7; // WTS_SESSION_LOCK

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.SessionChange && CanReleaseForSession((int)m.WParam))
            Stop("Windows가 잠겨 입력 차단을 해제했습니다.");
        else if (m.Msg == Native.Hotkey && registered && (int)m.WParam == Native.HotkeyId)
            LockRequested?.Invoke();
        else if (m.Msg == Native.ActionMessage && m.LParam == generation)
        {
            if (m.WParam == -1) Stop("입력 처리 오류로 차단을 해제했습니다.");
            else if (Active)
            {
                switch ((Decision)m.WParam)
                {
                    case Decision.Prompt: PromptRequested?.Invoke(); break;
                    case Decision.Cancel: CancelRequested?.Invoke(); break;
                    case Decision.LockWindows:
                        if (!Native.LockWorkStation()) WindowsLockFailed?.Invoke();
                        break;
                }
            }
        }
        base.WndProc(ref m);
    }

    private void Release()
    {
        Active = false;
        expiry.Stop();
        prompt = null;
        scope = 0;
        if (mouse != 0) Native.UnhookWindowsHookEx(mouse);
        if (keyboard != 0) Native.UnhookWindowsHookEx(keyboard);
        mouse = keyboard = 0;
        policy = new();
        sleepRequest?.Dispose();
        sleepRequest = null;
        displayRequest?.Dispose();
        displayRequest = null;
        if (subscribed) Native.WTSUnRegisterSessionNotification(Handle);
        subscribed = false;
    }

    internal void Stop(string reason)
    {
        if (!Active && keyboard == 0 && mouse == 0) return;
        ++generation;
        Release();
        if (!disposed) Register();
        Stopped?.Invoke(reason);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Release();
        Unregister();
        expiry.Dispose();
        DestroyHandle();
    }
}
