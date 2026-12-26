using System.Runtime.InteropServices;

namespace CodexInputGuard;

// TOUCHPAD_PARAMETERS_V1. The first bitfield is read-only, including Enabled and Active.
// Preserve every unrelated field when changing the external-mouse preference.
[StructLayout(LayoutKind.Sequential)]
internal struct PadParameters
{
    internal uint Version, MaxContacts, LegacyFeatures, Status, Options;
    internal uint Sensitivity, CursorSpeed, Feedback, ClickForce, ZoneWidth, ZoneHeight;

    internal readonly bool Present => (Status & 1) != 0;
    internal readonly bool ExternalMouse => (Status & 4) != 0;
    internal readonly bool Enabled => (Status & 8) != 0;
    internal readonly bool Active => (Status & 16) != 0;
    internal bool LeaveOn
    {
        readonly get => (Options & 1) != 0;
        set => Options = value ? Options | 1u : Options & ~1u;
    }
}

internal interface ITouchpad
{
    PadParameters? Read();
    bool Apply(PadParameters settings);
    bool CanToggle { get; }
    bool Toggle();
}

internal sealed class PrecisionTouchpad : ITouchpad
{
    private const uint GetParameters = 0xAE, SetParameters = 0xAF;
    private static readonly uint Size = (uint)Marshal.SizeOf<PadParameters>();

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool SystemParametersInfoW(uint action, uint size, ref PadParameters data, uint flags);

    public PadParameters? Read()
    {
        var data = new PadParameters { Version = 1 };
        return SystemParametersInfoW(GetParameters, Size, ref data, 0) && data.Version == 1 ? data : null;
    }

    // No SPIF_UPDATEINIFILE or broadcast. This is a temporary, in-session change.
    public bool Apply(PadParameters settings) => SystemParametersInfoW(SetParameters, Size, ref settings, 0);

    // INPUT's union is sized for MOUSEINPUT (eight bytes larger than KEYBDINPUT).
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        internal ushort Key, Scan;
        internal uint Flags, Time;
        internal nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Input
    {
        private uint type;
        private KeyboardInput keyboard;
        private uint padding1, padding2;

        internal static Input Key(Keys key, bool up) => new()
        {
            type = 1,
            keyboard = new KeyboardInput { Key = (ushort)key, Flags = (up ? 2u : 0) | (key == Keys.LWin ? 1u : 0) }
        };
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint SendInput(uint count, Input[] events, int size);

    public bool CanToggle => Native.GetForegroundWindow() != 0 &&
        InputReadiness.CanToggleTouchpad(Native.GetAsyncKeyState);

    public bool Toggle()
    {
        // Windows' precision touchpad toggle. Insert the entire chord in one batch.
        if (!CanToggle) return false;
        Keys[] keys = [Keys.ControlKey, Keys.LWin, Keys.F24];
        Input[] chord = [.. keys.Select(k => Input.Key(k, false)), .. keys.Reverse().Select(k => Input.Key(k, true))];
        int size = Marshal.SizeOf<Input>();
        uint sent = SendInput((uint)chord.Length, chord, size);
        if (sent > 0 && sent < chord.Length)
        {
            // Release only the keys whose downs were accepted without the corresponding ups.
            int held = Math.Min((int)sent, chord.Length - (int)sent);
            var release = keys.Take(held).Reverse().Select(k => Input.Key(k, true)).ToArray();
            SendInput((uint)held, release, size);
        }
        return sent >= 3;
    }
}
