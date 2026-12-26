using CodexInputGuard;
using System.Runtime.InteropServices;

internal static class TouchpadTests
{
    private sealed class Fake : ITouchpad
    {
        internal PadParameters State = new() { Version = 1, Status = 29, Options = 447, CursorSpeed = 8 };
        internal bool Supported = true, Reject;
        internal int Writes, Toggles;
        public bool CanToggle { get; set; } = true;
        public PadParameters? Read() => Supported ? State : null;
        public bool Apply(PadParameters settings)
        {
            Writes++;
            if (Reject) return false;
            State = settings;
            if (State.ExternalMouse)
                State.Status = State.LeaveOn ? State.Status | 16u : State.Status & ~16u;
            return true;
        }

        public bool Toggle()
        {
            Toggles++;
            if (Reject) return false;
            State.Status ^= 8; // Some Windows builds leave Active set when disabled.
            return true;
        }
    }

    internal static void Run(Action<bool, string> check)
    {
        check(Marshal.SizeOf<PadParameters>() == 44 &&
              Marshal.SizeOf<PrecisionTouchpad.Input>() == (IntPtr.Size == 8 ? 40 : 28),
            "Windows touchpad and keyboard input structure sizes");

        var pad = new Fake { Supported = false };
        var pause = new TouchpadPause(pad);
        check(pause.Update() == PadStatus.Unsupported && pause.Restore(), "unsupported SPI is harmless");
        pad.Supported = true;
        pad.State.Status = 0;
        check(pause.Update() == PadStatus.Absent, "missing precision touchpad");
        pad.State.Status = 21;
        check(pause.Update() == PadStatus.Disabled && pause.Restore(), "leave previously disabled pad off");
        pad.State.Status = 13;
        pad.State.LeaveOn = false;
        check(pause.Update() == PadStatus.Inactive && pause.Restore() && pad.Writes == 0 && pad.Toggles == 0,
            "leave existing mouse exclusion untouched");

        pad = new Fake();
        pause = new TouchpadPause(pad);
        check(pause.Update() == PadStatus.Inactive && pause.Update() == PadStatus.Inactive &&
            pad.State.Options == 446 && pad.Writes == 1 && pad.Toggles == 0, "suspend via external mouse only once");
        pad.State.CursorSpeed = 11;
        pad.State.Options ^= 128;
        check(pause.Restore() && pause.Restore() && pad.Writes == 2 && pad.State.Active &&
            pad.State.Options == (447 ^ 128) && pad.State.CursorSpeed == 11, "restore only our bit and preserve concurrent edits");

        pad = new Fake { Reject = true };
        pause = new TouchpadPause(pad);
        check(pause.Update() == PadStatus.Active && pause.Restore() && pad.Writes == 1 &&
            pad.Toggles == 0, "rejected SPI write is reported without a spurious restore");

        pad = new Fake();
        pause = new TouchpadPause(pad);
        pause.Update();
        pad.State.Status = 25; // Mouse disconnected, pad active.
        pad.CanToggle = false;
        check(pause.Update() == PadStatus.Active && pad.Toggles == 0, "hold off while keys are down");
        pad.CanToggle = true;
        check(pause.Update() == PadStatus.Disabled && pause.Update() == PadStatus.Disabled &&
            pad.Toggles == 1, "mouse removal switches to a verified one-time toggle");
        check(pause.Restore() && pad.State.Enabled && pad.State.LeaveOn && pad.Toggles == 2,
            "restore both changes after mouse removal");

        pad = new Fake();
        pad.State.Status = 25;
        pause = new TouchpadPause(pad);
        check(pause.Update() == PadStatus.Disabled && pad.Writes == 0, "no mouse uses the Windows toggle");
        pad.State.Status = 25;
        check(pause.Update() == PadStatus.Active && pause.Restore() && pad.Toggles == 1,
            "never toggle off a manually re-enabled touchpad");

        pad = new Fake { Reject = true };
        pad.State.Status = 25;
        pause = new TouchpadPause(pad);
        check(pause.Update() == PadStatus.Active && pause.Update() == PadStatus.Active &&
            pause.Restore() && pad.Toggles == 1, "failed toggle is not repeated or reversed");

        pad = new Fake();
        pause = new TouchpadPause(pad);
        pause.Update();
        pad.Reject = true;
        check(!pause.Restore(), "failed restoration is observable");

        pad = new Fake();
        pad.State.Status = 25;
        pause = new TouchpadPause(pad);
        pause.Update();
        pad.State.Status = 0;
        check(!pause.Restore() && pad.Toggles == 1, "never issue a restore toggle for a disconnected device");
    }

    // Explicit integration test, never part of the default suite or publish script.
    internal static async Task Live(Action<bool, string> check)
    {
        var device = new PrecisionTouchpad();
        var before = device.Read();
        check(TouchpadPause.Describe(before) == PadStatus.Active, "active precision touchpad required");
        using var session = TouchpadSession.Start() ?? throw new Exception("No helper");
        var paused = new TaskCompletionSource<PadStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = session.Observe(status => paused.TrySetResult(status));
        try
        {
            var status = await paused.Task.WaitAsync(TimeSpan.FromSeconds(8));
            check(status is PadStatus.Disabled or PadStatus.Inactive &&
                status == TouchpadPause.Describe(device.Read()), $"touchpad worker confirmed {status}");
        }
        finally
        {
            session.Stop();
            check(await worker.WaitAsync(TimeSpan.FromSeconds(15)), "helper confirmed restoration");
        }
        check(before.Equals(device.Read()), "all touchpad parameters restored");
    }
}
