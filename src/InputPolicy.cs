namespace CodexInputGuard;

internal enum Decision { Pass, Block, Prompt, Cancel, LockWindows }

/// <summary>Only shortcut state is retained. Never collect text in the global hooks.</summary>
internal sealed class InputPolicy
{
    private const int KeyboardInjected = 0x10, MouseInjected = 0x01;
    private int modifiers;
    private bool f9Down, opening, focusClick;
    private const int Ctrl = 3, Alt = 12, Win = 48;

    internal Decision Mouse(int flags, nuint message = 0, bool needsFocus = false, bool onField = false)
    {
        if ((flags & MouseInjected) != 0) return Decision.Pass;
        if (message == 0x202 && focusClick) // matching WM_LBUTTONUP after activation
        {
            focusClick = false;
            return onField ? Decision.Pass : Decision.Block;
        }
        if (!needsFocus) return Decision.Block;
        if (message == 0x200) return Decision.Pass; // WM_MOUSEMOVE
        if (message != 0x201 || !onField) return Decision.Block;
        focusClick = true;
        return Decision.Pass;
    }

    internal Decision Key(Keys key, bool up, int flags, bool passwordFocused)
    {
        if ((flags & KeyboardInjected) != 0) return Decision.Pass;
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
        if (key == Keys.Delete && ctrlAlt) return Decision.Pass;
        if (!up && key == Keys.L && (modifiers & Win) != 0) return Decision.LockWindows;
        if (!up && key == Keys.Escape) return Decision.Cancel;

        // Allow a Shift release even when the prompt lost focus while typing.
        if (up && key is Keys.LShiftKey or Keys.RShiftKey or Keys.ShiftKey) return Decision.Pass;
        if (!passwordFocused || modifiers != 0) return Decision.Block;
        return key switch
        {
            >= Keys.A and <= Keys.Z or >= Keys.D0 and <= Keys.D9 or
            >= Keys.NumPad0 and <= Keys.Divide or
            >= Keys.OemSemicolon and <= Keys.Oemtilde or >= Keys.OemOpenBrackets and <= Keys.OemQuotes or
            Keys.OemBackslash or Keys.Space or Keys.Back or Keys.Return or
            Keys.LShiftKey or Keys.RShiftKey or Keys.ShiftKey or Keys.CapsLock => Decision.Pass,
            _ => Decision.Block
        };
    }

    internal void ResetShortcut()
    {
        modifiers = 0;
        f9Down = opening = false;
    }
}
