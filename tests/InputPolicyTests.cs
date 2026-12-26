using CodexInputGuard;

// Pure policy checks. No hooks, generated input or changes to the desktop.
internal static class InputPolicyTests
{
    internal static void Run(Action<bool, string> check)
    {
        Mouse(check);
        Keyboard(check);
        Shortcuts(check);
    }

    private static void Mouse(Action<bool, string> check)
    {
        var filter = new InputPolicy();
        const uint pen = 0xFF515701, touch = 0xFF515781;
        // WM_MOUSEMOVE through WM_MOUSEHWHEEL, including double-clicks and X buttons.
        nuint[] messages = Enumerable.Range(0x200, 0x0F).Select(m => (nuint)m).ToArray();
        check(messages.All(m => filter.Mouse(0, m) == Decision.Block),
            "local movement, left/right/middle/X buttons and both wheel axes blocked");
        check(messages.All(m => filter.Mouse(1, m) == Decision.Pass &&
                                filter.Mouse(3, m, extraInfo: 0xFF515600) == Decision.Pass),
            "injected mouse input with unrelated extra info still works");
        check(messages.All(m => filter.Mouse(1, m, extraInfo: pen) == Decision.Block &&
                                filter.Mouse(3, m, extraInfo: touch) == Decision.Block),
            "promoted pen and touch mouse messages follow the local policy");
        check(messages.Where(m => m != 0x200 && m != 0x201).All(m =>
            filter.Mouse(1, m, true, true, touch, 11) == Decision.Block),
            "focus recovery grants no extra buttons, wheel, or unmatched release");
        check(filter.Mouse(1, 0x201, true, false, touch, 11) == Decision.Block &&
              filter.Mouse(1, 0x201, true, true, touch, 11) == Decision.Pass &&
              filter.Mouse(0, 0x202, false, true, field: 11) == Decision.Block &&
              filter.Mouse(1, 0x202, false, true, pen, 11) == Decision.Block &&
              filter.Mouse(1, 0x202) == Decision.Pass &&
              filter.Mouse(1, 0x202, false, true, touch, 11) == Decision.Pass,
            "only the original pointer finishes the recovery click, independent of automation");
        check(filter.Mouse(0, 0x201, true, true, field: 11) == Decision.Pass &&
              filter.Mouse(0, 0x202, field: 11) == Decision.Block &&
              filter.Mouse(0, 0x202, false, true, field: 11) == Decision.Block,
            "release outside the field without capture is consumed and never replayed");
        check(filter.Mouse(0, 0x201, true, true, field: 11) == Decision.Pass &&
              filter.Mouse(0, 0x202, false, true, field: 12) == Decision.Block,
            "a replacement password field cannot inherit a recovery click");
    }

    private static void Keyboard(Action<bool, string> check)
    {
        check(Enumerable.Range(1, 254).All(vk =>
        {
            var isolated = new InputPolicy();
            var key = (Keys)vk;
            return isolated.Key(key, false, 0, false) == (key == Keys.Escape ? Decision.Cancel : Decision.Block)
                && isolated.Key(key, true, 0, false) == Decision.Block
                && isolated.Key(key, false, 0x10, false) == Decision.Pass
                && isolated.Key(key, true, 0x12, false) == Decision.Pass;
        }), "all isolated virtual keys outside prompt, including media, browser and injected input");

        var filter = new InputPolicy();
        Decision Key(Keys key, bool up = false, bool focused = false, int flags = 0)
            => filter.Key(key, up, flags, focused);
        Keys[] blocked = [Keys.Tab, Keys.F4, Keys.PrintScreen, Keys.Delete, Keys.MediaPlayPause,
            Keys.BrowserBack, Keys.VolumeUp, Keys.LaunchMail, Keys.Pause, (Keys)256, (Keys)(-1)];
        check(blocked.All(k => Key(k, focused: true) == Decision.Block &&
                               Key(k, true, true) == Decision.Block),
            "navigation, media, application and invalid keys stay blocked in password field");
        Keys[] paired = [Keys.LShiftKey, Keys.RShiftKey, Keys.ShiftKey, Keys.Enter, Keys.CapsLock,
            Keys.A, Keys.NumPad5, Keys.OemQuestion, Keys.Back];
        check(paired.All(k => Key(k, true, true) == Decision.Block &&
                              Key(k, focused: true) == Decision.Pass &&
                              Key(k, focused: true) == Decision.Pass &&
                              Key(k) == Decision.Block &&
                              Key(k, true) == Decision.Pass &&
                              Key(k, true) == Decision.Block),
            "focus loss blocks repeats but finishes each accepted key exactly once");
        check(Key(Keys.RShiftKey, focused: true) == Decision.Pass &&
              Key(Keys.A, focused: true) == Decision.Pass &&
              Key(Keys.A, true, flags: 0x10) == Decision.Pass &&
              Key(Keys.LControlKey) == Decision.Block &&
              Key(Keys.A, focused: true) == Decision.Block &&
              Key(Keys.A, true) == Decision.Pass &&
              Key(Keys.LShiftKey, true) == Decision.Block &&
              Key(Keys.RShiftKey, true) == Decision.Pass,
            "overlapping physical presses survive injected releases and modifier changes");
    }

    private static void Shortcuts(Action<bool, string> check)
    {
        var filter = new InputPolicy();
        Decision Key(Keys key, bool up = false, int flags = 0) => filter.Key(key, up, flags, false);
        Key(Keys.RControlKey);
        Key(Keys.RMenu);
        check(Key(Keys.F9, flags: 0x10) == Decision.Pass &&
              Key(Keys.F9) == Decision.Prompt && Key(Keys.F9) == Decision.Block &&
              Key(Keys.F9, true) == Decision.Block && Key(Keys.F9) == Decision.Block,
            "only the physical shortcut opens once and stale modifiers cannot reopen it");
        Key(Keys.F9, true);
        Key(Keys.LControlKey);
        Key(Keys.LMenu);
        check(Key(Keys.Delete) == Decision.Pass &&
              Key(Keys.LMenu, true) == Decision.Block && Key(Keys.Delete, true) == Decision.Pass &&
              Key(Keys.Delete) == Decision.Block, "secure attention release after Alt is lifted");
        Key(Keys.LControlKey, true);
        Key(Keys.RWin);
        check(Key(Keys.L, flags: 0x10) == Decision.Pass &&
              Key(Keys.L) == Decision.LockWindows && Key(Keys.RWin, true) == Decision.Block &&
              Key(Keys.L, true) == Decision.Block, "emergency lock requires physical Win and L");
    }
}
