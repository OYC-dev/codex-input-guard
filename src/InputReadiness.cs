namespace CodexInputGuard;

internal sealed class InputReadiness : IDisposable
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 50 };
    private long startedAt;

    internal bool Enabled => timer.Enabled;
    internal event Action? Ready;

    internal InputReadiness(Func<int, short> state)
    {
        timer.Tick += (_, _) =>
        {
            if (WaitForRelease(Environment.TickCount64 - startedAt, state)) return;
            timer.Stop();
            Ready?.Invoke();
        };
    }

    internal void Start()
    {
        if (timer.Enabled) return;
        startedAt = Environment.TickCount64;
        timer.Start();
    }

    public void Dispose() => timer.Dispose();

    // Give the initiating gesture a chance to finish. Do not require global keyboard
    // inactivity: media/IME states can linger, and automation may already be typing.
    private static readonly Keys[] GestureKeys =
    [
        Keys.F9, Keys.LControlKey, Keys.RControlKey, Keys.LMenu, Keys.RMenu,
        Keys.LShiftKey, Keys.RShiftKey, Keys.LWin, Keys.RWin,
        Keys.LButton, Keys.RButton, Keys.MButton, Keys.XButton1, Keys.XButton2
    ];

    private static bool GestureHeld(Func<int, short> state)
    {
        foreach (var key in GestureKeys)
            if (state((int)key) < 0) return true;
        return false;
    }

    internal static bool WaitForRelease(long elapsed, Func<int, short> state) =>
        elapsed < 500 && GestureHeld(state);

    // Unlike guard startup, never force Ctrl+Win+F24 through conflicting modifiers.
    internal static bool CanToggleTouchpad(Func<int, short> state) =>
        !GestureHeld(state) && state((int)Keys.F24) >= 0 && state((int)Keys.Enter) >= 0;
}
