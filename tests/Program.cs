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
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args is ["--probe"]) { Application.Run(new Probe()); return; }
        if (args is ["--expiry"])
        {
            using var target = new Form();
            using var guard = new InputGuard();
            using var loop = new ApplicationContext();
            using var timeout = new System.Windows.Forms.Timer { Interval = 25_000 };
            timeout.Tick += (_, _) => loop.ExitThread();
            guard.Stopped += _ => loop.ExitThread();
            long start = Environment.TickCount64;
            guard.Start(true, target.Handle);
            Check(guard.Active && guard.SleepPreventionRequested, "trial power request acquired");
            timeout.Start();
            Application.Run(loop);
            Check(Environment.TickCount64 - start >= 14_500 && !guard.Active && !guard.SleepPreventionRequested,
                "trial timer released input hooks and power request");
            return;
        }

        var filter = new InputPolicy();
        Decision Key(Keys key, bool up = false, int flags = 0, bool focused = false)
            => filter.Key(key, up, flags, focused);
        Check(Key(Keys.A) == Decision.Block && Key(Keys.A, true) == Decision.Block, "local key down/up");
        Check(Key(Keys.A, flags: 16) == Decision.Pass && Key(Keys.A, true, 18) == Decision.Pass, "injected keys");
        Check(InputPolicy.Mouse(0) == Decision.Block && InputPolicy.Mouse(1) == Decision.Pass &&
              InputPolicy.Mouse(3) == Decision.Pass, "mouse flags");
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
            using var option = new SleepMenuItem(powerPath, Warn);
            Check(option.Checked && !File.Exists(powerPath), "upgrading to 1.1 defaults to on without writing files");
            option.PerformClick();
            using var restarted = new SleepMenuItem(powerPath, Warn);
            Check(!option.Checked && !restarted.Checked, "tray switch persists off");
            restarted.PerformClick();
            using var enabled = new SleepMenuItem(powerPath, Warn);
            Check(enabled.Checked && !File.Exists(path) && warnings == 0, "tray switch persists on without touching credentials");
            File.WriteAllText(powerPath, "{");
            using var recovered = new SleepMenuItem(powerPath, Warn);
            Check(recovered.Checked && warnings == 1, "invalid preferences use default and warn");
            using var unwritable = new SleepMenuItem(Path.Combine(powerPath, "test.json"), Warn);
            unwritable.PerformClick();
            Check(unwritable.Checked && warnings == 2, "failed save retains previous setting");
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
            Check(!guard.SleepPreventionRequested, "idle tray has no power request");
            guard.Start(false, target.Handle, preventSleep: false);
            Check(guard.Active && !guard.SleepPreventionRequested, "guard works without sleep prevention");
            guard.Stop("off");
            guard.Start(false, target.Handle, preventSleep: true);
            Check(guard.Active, "scoped keyboard and mouse hooks installed");
            Check(guard.SleepPreventionRequested, "Windows accepted the system power request");
            guard.Stop("cleanup");
            Check(!guard.Active && !guard.SleepPreventionRequested, "hooks and power request released");
            guard.Start(true, target.Handle);
            Check(guard.SleepPreventionRequested, "trial requests system power");
            guard.Dispose();
            Check(!guard.Active && !guard.SleepPreventionRequested, "cleanup after disposal");
        }
        Console.WriteLine($"Passed {count} checks.");
    }
}
