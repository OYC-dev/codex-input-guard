namespace CodexInputGuard;

internal enum PadStatus { Unsupported, Absent, Disabled, Inactive, Active, Starting, Failed, Off }

/// <summary>Only undo changes made by this session. A toggle must never be retried blindly.</summary>
internal sealed class TouchpadPause(ITouchpad device)
{
    private bool triedMouse, restoreMouse, triedToggle, toggleSent;

    internal static PadStatus Describe(PadParameters? state) => state switch
    {
        null => PadStatus.Unsupported,
        { Present: false } => PadStatus.Absent,
        // Some builds still set Active after the master switch has been turned off.
        { Enabled: false } => PadStatus.Disabled,
        { Active: false } => PadStatus.Inactive,
        _ => PadStatus.Active
    };

    internal PadStatus Update()
    {
        PadParameters? state = device.Read();
        if (state is not { Present: true, Enabled: true, Active: true } current)
            return Describe(state);

        if (current.ExternalMouse)
        {
            if (!triedMouse && current.LeaveOn)
            {
                triedMouse = true;
                current.LeaveOn = false;
                restoreMouse = device.Apply(current);
            }
        }
        else if (!triedToggle && device.CanToggle)
        {
            // Also covers an external mouse being removed while the guard is active.
            triedToggle = true;
            toggleSent = device.Toggle();
            if (toggleSent) WaitForEnabled(false);
        }
        return Describe(device.Read());
    }

    private bool WaitForEnabled(bool desired)
    {
        for (int i = 0; i < 80; ++i)
        {
            if (device.Read() is { Present: true } state && state.Enabled == desired) return true;
            Thread.Sleep(25);
        }
        return false;
    }

    internal bool Restore()
    {
        if (!restoreMouse && !toggleSent) return true;
        var snapshot = device.Read();
        for (int i = 0; snapshot == null && i < 10; ++i)
        {
            Thread.Sleep(50);
            snapshot = device.Read();
        }
        if (snapshot is not { } current) return false;
        if (restoreMouse && !current.LeaveOn)
        {
            current.LeaveOn = true;
            device.Apply(current);
        }

        if (toggleSent && current.Present && !current.Enabled)
        {
            // Windows may be on the secure desktop, or the user may still be holding Enter.
            // Always re-check state after waiting, before sending the non-idempotent shortcut.
            int busyTicks = 0, rejected = 0;
            while (true)
            {
                if (device.CanToggle)
                {
                    if (device.Read() is not { Present: true } latest) return false;
                    if (latest.Enabled) break;
                    if (device.Toggle())
                    {
                        if (!WaitForEnabled(true)) return false;
                        break;
                    }
                    if (++rejected == 3) return false;
                }
                if (Native.GetForegroundWindow() != 0 && ++busyTicks >= 100) return false;
                Thread.Sleep(100);
            }
        }

        bool restored = device.Read() is { } after &&
            (!restoreMouse || after.LeaveOn) && (!toggleSent || (after.Present && after.Enabled));
        if (restored) restoreMouse = toggleSent = false;
        return restored;
    }
}
