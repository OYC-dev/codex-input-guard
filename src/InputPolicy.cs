namespace CodexInputGuard;

internal enum Decision { Pass, Block, Prompt, Cancel, LockWindows }

/// <summary>Track shortcuts and outstanding releases only, never text or input history.</summary>
internal sealed class InputPolicy
{
    private const int KeyboardInjected = 0x10, MouseInjected = 0x01;
    private const uint PenOrTouchSignature = 0xFF515700, SignatureMask = 0xFFFFFF00;
    private readonly bool[] passedDown = new bool[256];
    private int modifiers;
    private bool f9Down, opening;
    private (nint Field, uint Pointer)? focusClick;
    private const int Ctrl = 3, Alt = 12, Win = 48;

    internal Decision Mouse(int flags, nuint message = 0, bool needsFocus = false, bool onField = false,
        uint extraInfo = 0, nint field = 0)
    {
        // Windows can mark mouse messages promoted from a pen/touch contact as injected.
        // The low byte of MI_WP_SIGNATURE identifies the pointer and input type.
        uint pointer = (extraInfo & SignatureMask) == PenOrTouchSignature ? extraInfo : 0;
        if ((flags & MouseInjected) != 0 && pointer == 0) return Decision.Pass;
        if (message == 0x202 && focusClick is { } click && click.Pointer == pointer)
        {
            focusClick = null;
            return onField && click.Field == field ? Decision.Pass : Decision.Block;
        }
        if (!needsFocus) return Decision.Block;
        if (message == 0x200) return Decision.Pass; // WM_MOUSEMOVE
        if (message != 0x201 || !onField) return Decision.Block;
        focusClick = (field, pointer);
        return Decision.Pass;
    }

    internal Decision Key(Keys key, bool up, int flags, bool passwordFocused)
    {
        if ((flags & KeyboardInjected) != 0) return Decision.Pass;
        if ((uint)key >= passedDown.Length) return Decision.Block;
        int bit = key switch
        {
            Keys.ControlKey or Keys.LControlKey => 1, Keys.RControlKey => 2,
            Keys.Menu or Keys.LMenu => 4, Keys.RMenu => 8,
            Keys.LWin => 16, Keys.RWin => 32,
            _ => 0
        };
        modifiers = up ? modifiers & ~bit : modifiers | bit;
        bool ctrlAlt = (modifiers & Ctrl) != 0 && (modifiers & Alt) != 0;
        if (key == Keys.F9)
        {
            bool pressed = !up && !f9Down;
            f9Down = !up;
            if (up && opening)
            {
                // The hook swallowed the entire chord. A missing Ctrl/Alt key-up must
                // not keep blocking the text box for the rest of the guarded session.
                ResetShortcut();
            }
            if (!pressed || !ctrlAlt) return Decision.Block;
            opening = true;
            return Decision.Prompt;
        }
        // A passed press still needs its release when focus changes or verification starts.
        // Auto-repeat is a fresh down decision, never permission to type into another app.
        if (up)
        {
            if (!passedDown[(int)key]) return Decision.Block;
            passedDown[(int)key] = false;
            return Decision.Pass;
        }
        if (key == Keys.L && (modifiers & Win) != 0) return Decision.LockWindows;
        if (key == Keys.Escape) return Decision.Cancel;

        bool secureAttention = key == Keys.Delete && ctrlAlt;
        if (!secureAttention && (!passwordFocused || modifiers != 0 || !PasswordKey(key)))
            return Decision.Block;
        passedDown[(int)key] = true;
        return Decision.Pass;
    }

    private static bool PasswordKey(Keys key) => key is
        >= Keys.A and <= Keys.Z or >= Keys.D0 and <= Keys.D9 or
        >= Keys.NumPad0 and <= Keys.Divide or
        >= Keys.OemSemicolon and <= Keys.Oemtilde or >= Keys.OemOpenBrackets and <= Keys.OemQuotes or
        Keys.OemBackslash or Keys.Space or Keys.Back or Keys.Return or
        Keys.LShiftKey or Keys.RShiftKey or Keys.ShiftKey or Keys.CapsLock;

    internal void ResetShortcut()
    {
        modifiers = 0;
        f9Down = opening = false;
    }
}
