using CodexInputGuard;

internal static class StartTests
{
    // Replay Windows key-state snapshots without typing into or locking the desktop.
    internal static void Run(Action<bool, string> check)
    {
        static int StartedAt(Func<int, int, bool> down)
        {
            for (int ms = 50; ms <= 3000; ms += 50)
            {
                if (!InputReadiness.WaitForRelease(ms, vk => down(ms, vk) ? short.MinValue : (short)0))
                    return ms;
            }
            return -1;
        }

        check(StartedAt((_, _) => false) == 50, "released tray click starts on first tick");
        check(StartedAt((_, k) => k == (int)Keys.VolumeUp) == 50,
            "persistent media key does not cancel a tray start");
        check(StartedAt((_, k) => k is 0x07 or 0x15 or 0xE7 or 0xFE) == 50,
            "reserved, IME and packet states cannot veto the 15 second trial");
        check(StartedAt((t, k) => k == (t / 50 % 2 == 0 ? (int)Keys.A : (int)Keys.B)) == 50,
            "overlapping typing needs no globally idle sample");
        check(StartedAt((t, k) => k == (int)Keys.F9 && t < 150 ||
            k == (int)Keys.LControlKey && t < 250 || k == (int)Keys.RMenu && t < 350) == 350,
            "give staggered Ctrl Alt F9 releases time to finish");
        check(StartedAt((t, k) => k == (int)Keys.LButton && t < 200) == 200, "finish tray double-click first");
        check(StartedAt((_, k) => k is (int)Keys.F9 or (int)Keys.LControlKey or (int)Keys.LMenu) is > 0 and <= 500,
            "holding the hotkey for more than three seconds still starts promptly");
        check(StartedAt((_, k) => k == (int)Keys.XButton2) is > 0 and <= 500,
            "held side button does not veto arming");

        static short Down(bool pressed) => pressed ? short.MinValue : (short)0;
        check(!InputReadiness.WaitForRelease(50, _ => 1), "recently pressed low bit is not a held key");
        check(InputReadiness.CanToggleTouchpad(k => Down(k is (int)Keys.VolumeUp or 0x15 or 0xFE)),
            "unrelated key state cannot prevent touchpad restoration");
        Keys[] conflicts = [Keys.F24, Keys.Enter, Keys.LWin, Keys.RWin, Keys.RMenu,
            Keys.LControlKey, Keys.RShiftKey, Keys.LButton, Keys.F9];
        check(conflicts.All(key => !InputReadiness.CanToggleTouchpad(k => Down(k == (int)key))),
            "touchpad shortcut still waits for interfering keys and buttons");
        var policy = InputPolicy.AtStart(k => Down(k is (int)Keys.A or (int)Keys.VolumeUp or
            (int)Keys.LControlKey or (int)Keys.LMenu or (int)Keys.F9), false);
        Decision Key(Keys key, bool up = false, int flags = 0) => policy.Key(key, up, flags, false);
        check(Key(Keys.A) == Decision.Block && Key(Keys.A, true) == Decision.Pass &&
              Key(Keys.A, true) == Decision.Block && Key(Keys.VolumeUp, true) == Decision.Pass,
            "only one release for a held key, no repeats");
        check(Key(Keys.F9) == Decision.Block && Key(Keys.F9, true) == Decision.Pass &&
              Key(Keys.LMenu, true) == Decision.Pass && Key(Keys.LControlKey, true) == Decision.Pass &&
              Key(Keys.F9, true) == Decision.Block, "finish original hotkey without opening the prompt");
        Key(Keys.LControlKey);
        Key(Keys.LMenu);
        check(Key(Keys.F9) == Decision.Prompt, "a fresh shortcut opens the password prompt");
        var buttons = InputPolicy.AtStart(k => Down(k is (int)Keys.RButton or (int)Keys.XButton2), false);
        check(buttons.Mouse(0, 0x205) == Decision.Pass && buttons.Mouse(0, 0x205) == Decision.Block &&
              buttons.Mouse(0, 0x20C, xButton: 1) == Decision.Block &&
              buttons.Mouse(0, 0x20C, xButton: 2) == Decision.Pass &&
              buttons.Mouse(0, 0x20C, xButton: 2) == Decision.Block, "held right and side buttons release once");
        var swapped = InputPolicy.AtStart(k => Down(k == (int)Keys.LButton), true);
        check(swapped.Mouse(0, 0x202) == Decision.Block && swapped.Mouse(0, 0x205) == Decision.Pass,
            "swapped primary button maps to logical release");
        var stale = InputPolicy.AtStart(k => Down(k == (int)Keys.LButton), false);
        check(stale.Mouse(0, 0x201) == Decision.Block && stale.Mouse(0, 0x202) == Decision.Block,
            "a new blocked click cannot inherit a stale release");
        var injected = InputPolicy.AtStart(k => Down(k == (int)Keys.A), false);
        check(injected.Key(Keys.A, true, 0x10, false) == Decision.Pass &&
              injected.Key(Keys.A, false, 0, true) == Decision.Pass,
            "an automation key held at startup does not block later password input");
        var staleChord = InputPolicy.AtStart(k => Down(k is (int)Keys.LControlKey or (int)Keys.LMenu
            or (int)Keys.F9), false);
        staleChord.Key(Keys.LControlKey, false, 0, false);
        staleChord.Key(Keys.LMenu, false, 0, false);
        check(staleChord.Key(Keys.F9, false, 0, false) == Decision.Prompt,
            "fresh physical chord recovers even from a stale startup snapshot");
        var beforePrompt = InputPolicy.AtStart(k => Down(k is (int)Keys.A or (int)Keys.B), false);
        beforePrompt.PreparePrompt(k => Down(k == (int)Keys.B));
        check(beforePrompt.Key(Keys.A, false, 0, true) == Decision.Pass &&
              beforePrompt.Key(Keys.B, false, 0, true) == Decision.Block,
            "prompt drops a missing A release but not a still-held B");
    }
}
