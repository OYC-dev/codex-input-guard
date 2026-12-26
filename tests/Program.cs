using CodexInputGuard;

internal static class Program
{
    private static int count;
    private static void Check(bool result, string name)
    {
        if (!result) throw new InvalidOperationException(name);
        Console.WriteLine($"OK   {name}");
        ++count;
    }

    [STAThread]
    private static void Main(string[] args)
    {
        if (args is [TouchpadSession.WorkerArgument])
        {
            Environment.ExitCode = TouchpadSession.RunWorker();
            return;
        }
        if (args is ["--touchpad"]) { TouchpadTests.Live(Check).GetAwaiter().GetResult(); return; }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args is ["--start"])
        {
            int failed = 0;
            StartTests.Run((ok, name) =>
            {
                Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}");
                if (!ok) failed++;
            });
            Environment.ExitCode = failed == 0 ? 0 : 1;
            return;
        }
        if (args is ["--probe"]) { Application.Run(new Probe()); return; }
        if (args is ["--focus"])
        {
            // Empty test form only. Do not load any saved credential, send input or install hooks.
            using var dialog = new PasswordForm(true, false) { ShowInTaskbar = false, Opacity = 0 };
            var field = dialog.Controls.OfType<TextBox>().Single();
            dialog.ActiveControl = dialog.Controls.OfType<Button>().First();
            dialog.Show();
            Application.DoEvents();
            Check(field.Bounds.Right <= dialog.ClientSize.Width && field.Width >= 420 * dialog.DeviceDpi / 96,
                "password field fits the per-monitor DPI layout");
            Check(dialog.ActiveControl == field, "opening the unlock form restores its password control");
            dialog.ActiveControl = dialog.Controls.OfType<Button>().Last();
            Check(!dialog.PasswordFocused, "focus on a button never authorizes password typing");
            dialog.RefocusPassword();
            Check(dialog.ActiveControl == field, "repeating shortcut selects password control again");
            Check(dialog.UnlockField == field.Handle, "target is the live password control");
            if (Native.GetForegroundWindow() == dialog.Handle)
                Check(dialog.PasswordFocused, "foreground prompt is ready for keyboard input");
            else
                Check(!dialog.PasswordFocused, "inactive prompt still rejects keys");
            dialog.Hide();
            Check(dialog.UnlockField == 0 && !dialog.PasswordFocused, "hidden prompt cannot receive local input");
            return;
        }
        if (args is ["--expiry"])
        {
            using var target = new Form();
            using var guard = new InputGuard();
            using var loop = new ApplicationContext();
            using var timeout = new System.Windows.Forms.Timer { Interval = 25_000 };
            timeout.Tick += (_, _) => loop.ExitThread();
            guard.Stopped += _ => loop.ExitThread();
            // Keep reporting a held chord on the tray's actual timer. No real input is sent.
            using var arm = new InputReadiness(k => k is (int)Keys.LControlKey or
                (int)Keys.LMenu or (int)Keys.F9 or (int)Keys.VolumeUp ? short.MinValue : (short)0);
            long request = Environment.TickCount64, start = 0;
            int starts = 0;
            arm.Ready += () =>
            {
                starts++;
                start = Environment.TickCount64;
                guard.Start(true, target.Handle);
                Check(guard.Active && guard.SleepPreventionRequested && guard.DisplayRequested,
                    "trial power requests acquired after arming");
            };
            arm.Start();
            arm.Start();
            timeout.Start();
            Application.Run(loop);
            Check(starts == 1 && start - request is >= 500 and < 3000 && !arm.Enabled,
                "held chord and duplicate requests start once before the old cancellation deadline");
            Check(Environment.TickCount64 - start >= 14_500 && !guard.Active &&
                !guard.SleepPreventionRequested && !guard.DisplayRequested,
                "trial timer released input hooks and both power requests");
            return;
        }

        StartTests.Run(Check);
        InputPolicyTests.Run(Check);
        TouchpadTests.Run(Check);
        var filter = new InputPolicy();
        Decision Key(Keys key, bool up = false, int flags = 0, bool focused = false)
            => filter.Key(key, up, flags, focused);
        Check(Key(Keys.A) == Decision.Block && Key(Keys.A, true) == Decision.Block, "local key down/up");
        Check(Key(Keys.A, flags: 16) == Decision.Pass && Key(Keys.A, true, 18) == Decision.Pass, "injected keys");
        Check(filter.Mouse(0) == Decision.Block && filter.Mouse(1) == Decision.Pass &&
              filter.Mouse(3) == Decision.Pass, "mouse flags");
        Check(filter.Mouse(0, 0x200, needsFocus: true) == Decision.Pass &&
              filter.Mouse(0, 0x200) == Decision.Block, "mouse can move only to recover prompt focus");
        Check(filter.Mouse(0, 0x201, needsFocus: true) == Decision.Block &&
              filter.Mouse(0, 0x204, true, true) == Decision.Block &&
              filter.Mouse(0, 0x20A, true, true) == Decision.Block, "block background clicks, right click and wheel");
        Check(filter.Mouse(0, 0x201, true, true) == Decision.Pass &&
              filter.Mouse(0, 0x202, false, true) == Decision.Pass, "password field accepts one focus click");
        Check(filter.Mouse(0, 0x202, false, true) == Decision.Block &&
              filter.Mouse(0, 0x201, false, true) == Decision.Block, "no stray click after focus recovery");
        Key(Keys.LControlKey, flags: 16);
        Key(Keys.LMenu);
        Check(Key(Keys.F9) == Decision.Block, "injected modifier cannot open prompt");
        Key(Keys.F9, true);
        Key(Keys.RControlKey);
        Check(Key(Keys.F9) == Decision.Prompt && Key(Keys.F9) == Decision.Block, "unlock chord and auto-repeat");
        Check(Key(Keys.Delete) == Decision.Pass, "leave secure attention to Windows");
        Check(Key(Keys.A, focused: true) == Decision.Block, "no modified commands in prompt");
        Key(Keys.F9, true);
        Key(Keys.RControlKey, true);
        Key(Keys.LMenu, true);
        Check(Key(Keys.A, focused: true) == Decision.Pass && Key(Keys.A) == Decision.Block, "only while password field focused");
        Check(Key(Keys.Tab, focused: true) == Decision.Block && Key(Keys.F4, focused: true) == Decision.Block, "prevent navigation");
        Check(Key(Keys.OemQuestion, focused: true) == Decision.Pass, "printable punctuation");
        Check(Key(Keys.Escape) == Decision.Cancel && Key(Keys.Enter, focused: true) == Decision.Pass, "cancel and submit");
        Key(Keys.LWin);
        Check(Key(Keys.L) == Decision.LockWindows, "emergency lock");
        Key(Keys.LWin, true);
        Check(Key(Keys.L) == Decision.Block, "reset win modifier");

        // No Ctrl-up event arrives after opening the prompt.
        Key(Keys.LControlKey);
        Key(Keys.LMenu);
        Check(Key(Keys.F9) == Decision.Prompt, "open prompt for missing key-up case");
        Key(Keys.F9, true);
        Key(Keys.LMenu, true);
        Check(Key(Keys.A) == Decision.Block, "no password key reaches another app");
        Check(Key(Keys.A, focused: true) == Decision.Pass, "shortcut state cannot strand the password field");

        string folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var path = Path.Combine(folder, "settings.json");
        try
        {
            string secret = Guid.NewGuid().ToString("N");
            var first = Credential.Create(secret);
            var second = Credential.Create(secret);
            Check(!first.Salt.SequenceEqual(second.Salt), "random salt");
            first.Save(path);
            Check(!File.ReadAllText(path).Contains(secret), "no plaintext in settings");
            var loaded = Credential.Read(path);
            Check(loaded.Verify(secret) && !loaded.Verify(secret + "!"), "correct and incorrect password");
            second.Save(path);
            Check(Credential.Read(path).Salt.SequenceEqual(second.Salt), "atomic settings replacement");
            string replacement = Guid.NewGuid().ToString("N");
            Check(Credential.Read(path).Verify(secret) && !Credential.Read(path).Verify(replacement),
                "existing password required before change");
            Credential.Create(replacement).Save(path);
            var changed = Credential.Read(path);
            Check(changed.Verify(replacement) && !changed.Verify(secret),
                "after save and reload only the new password works");
            File.WriteAllText(path, "{}");
            try { Credential.Read(path); throw new Exception("invalid file accepted"); }
            catch (InvalidDataException) { Check(true, "corrupt settings rejected"); }
            Check(!Credential.Valid("1234567") && !Credential.Valid("가나다라마바사아") &&
                  Credential.Valid("Test %01!") && !Credential.Valid(new string('a', 65)), "password character rules");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }

        string powerPath = Path.Combine(folder, "preferences.json");
        try
        {
            int warnings = 0;
            void Warn(string _) => ++warnings;
            using var option = new GuardOptions(powerPath, Warn);
            Check(option.Sleep.Checked && option.Display.Checked && !File.Exists(powerPath), "power defaults without writing files");
            option.Sleep.PerformClick();
            using var restarted = new GuardOptions(powerPath, Warn);
            Check(!option.Sleep.Checked && !restarted.Sleep.Checked && restarted.Display.Checked, "tray switch persists off");
            restarted.Sleep.PerformClick();
            using var enabled = new GuardOptions(powerPath, Warn);
            Check(enabled.Sleep.Checked && !File.Exists(path) && warnings == 0, "tray switch persists on without touching credentials");
            File.WriteAllText(powerPath, "{");
            using var recovered = new GuardOptions(powerPath, Warn);
            Check(recovered.Sleep.Checked && recovered.Display.Checked && warnings == 1, "invalid preferences use default and warn");
            using var unwritable = new GuardOptions(Path.Combine(powerPath, "test.json"), Warn);
            unwritable.Display.PerformClick();
            Check(unwritable.Display.Checked && warnings == 2, "failed save retains previous setting");
            File.WriteAllText(powerPath, """{"PreventSleep":true,"PreventDisplayOff":false}""");
            using var separate = new GuardOptions(powerPath, Warn);
            separate.Sleep.PerformClick();
            using var bothOff = new GuardOptions(powerPath, Warn);
            Check(!bothOff.Display.Checked && !bothOff.Sleep.Checked,
                "sleep switch preserves the separate display preference");
            File.WriteAllText(powerPath, """{"PreventSleep":false}""");
            using var upgraded = new GuardOptions(powerPath, Warn);
            Check(!upgraded.Sleep.Checked && upgraded.Display.Checked, "1.1 upgrade preserves sleep preference");
            upgraded.Display.PerformClick();
            using var reloaded = new GuardOptions(powerPath, Warn);
            Check(!reloaded.Display.Checked && !reloaded.Sleep.Checked, "display switch persists independently");
            Check(reloaded.Touchpad.Checked, "pre-1.3 upgrade enables touchpad pause");
            reloaded.Touchpad.PerformClick();
            reloaded.Sleep.PerformClick();
            using var latest = new GuardOptions(powerPath, Warn);
            Check(!latest.Touchpad.Checked && latest.Sleep.Checked && !latest.Display.Checked,
                "touchpad opt-out persists independently of both power preferences");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }

        long now = 1000;
        var attempts = new RetryGate();
        for (int i=0; i<5; ++i) attempts.Failed(now);
        Check(attempts.Remaining(now) == 30 && attempts.Remaining(now+30000) == 0, "retry delay");
        Check(InputGuard.CanReleaseForSession(0x7) && !InputGuard.CanReleaseForSession(0x8), "confirmed Windows session lock only");
        using (var guard = new InputGuard())
        {
            using var target = new Form();
            Check(!guard.SleepPreventionRequested && !guard.DisplayRequested, "idle tray has no power request");
            guard.Start(false, target.Handle, preventSleep: false, preventDisplayOff: false);
            Check(guard.Active && !guard.SleepPreventionRequested && !guard.DisplayRequested, "both options disabled");
            guard.Stop("off");
            guard.Start(false, target.Handle, preventSleep: false, preventDisplayOff: true);
            Check(guard.DisplayRequested && !guard.SleepPreventionRequested, "Windows accepted display-only request");
            guard.Stop("display only");
            Check(!guard.DisplayRequested, "display request released at unlock");
            guard.Start(false, target.Handle, preventSleep: true, preventDisplayOff: false);
            Check(guard.Active, "scoped keyboard and mouse hooks installed");
            Check(guard.SleepPreventionRequested && !guard.DisplayRequested, "Windows accepted system-only request");
            guard.Stop("cleanup");
            Check(!guard.Active && !guard.SleepPreventionRequested, "hooks and power request released");
            guard.Start(true, target.Handle);
            Check(guard.SleepPreventionRequested && guard.DisplayRequested, "trial requests system and display power");
            guard.Dispose();
            Check(!guard.Active && !guard.SleepPreventionRequested && !guard.DisplayRequested, "cleanup after disposal");
        }
        Console.WriteLine($"Passed {count} checks.");
    }
}
