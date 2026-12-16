using System.ComponentModel;

namespace CodexInputGuard;

internal sealed class TrayApp : ApplicationContext
{
    private const string Title = "Codex Input Guard";
    private const string Hotkey = "Ctrl + Alt + F9";
    private readonly InputGuard guard = new();
    private readonly RetryGate gate = new();
    private readonly Icon idle = GuardIcon.Create(false), active = GuardIcon.Create(true);
    private readonly NotifyIcon tray = new();
    private readonly ContextMenuStrip menu = new();
    private readonly SleepMenuItem preventSleep;
    private readonly ToolStripMenuItem toggle = new(), trial = new("15초 차단 시험"), settings = new("비밀번호 설정"),
        quit = new("종료");
    private readonly System.Windows.Forms.Timer arm = new() { Interval = 50 };
    private PasswordForm? form;
    private Credential? credential;
    private bool testing, disposed;
    private long startAt;

    internal TrayApp()
    {
        toggle.Click += (_, _) => Toggle();
        trial.Click += (_, _) => RequestLock(true);
        settings.Click += (_, _) => Configure();
        quit.Click += (_, _) => { if (!guard.Active && form == null) ExitThread(); };
        tray.Icon = idle;
        tray.Visible = true;
        string preferences = Path.Combine(Path.GetDirectoryName(Credential.Location)!, "preferences.json");
        preventSleep = new SleepMenuItem(preferences, Notify);
        menu.Items.AddRange(new ToolStripItem[] { toggle, trial, new ToolStripSeparator(),
            preventSleep, settings, new ToolStripSeparator(), quit });
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (_, _) => Toggle();
        guard.LockRequested += () => RequestLock(false);
        guard.PromptRequested += Prompt;
        guard.CancelRequested += () => { if (guard.Active) form?.Close(); };
        guard.WindowsLockFailed += () => Notify("Windows 잠금 요청에 실패했습니다. Ctrl + Alt + Delete를 사용하세요.");
        guard.Stopped += reason =>
        {
            form?.Close();
            testing = false;
            RefreshMenu();
            Notify(reason);
        };
        arm.Tick += (_, _) => TryStart();
        RefreshMenu();
        Application.Idle += FirstRun;
    }

    private void FirstRun(object? sender, EventArgs e)
    {
        Application.Idle -= FirstRun;
        if (disposed) return;
        if (!File.Exists(Credential.Location)) Configure();
        else if (LoadCredential())
        {
            RefreshMenu();
            Notify("대기 중입니다. " + ShortcutInfo());
        }
    }

    private string ShortcutInfo() => guard.ShortcutAvailable
        ? $"{Hotkey}로 차단을 시작하세요."
        : $"다른 앱이 {Hotkey}를 사용 중입니다. 트레이에서 시작하세요. 차단 중에는 단축키로 해제할 수 있습니다.";

    private void Notify(string message)
    {
        if (!disposed) tray.ShowBalloonTip(3500, Title, message, ToolTipIcon.Info);
    }

    private void RefreshMenu()
    {
        bool locked = guard.Active;
        bool ready = form == null && !arm.Enabled;
        toggle.Text = locked ? "비밀번호로 해제…" : "입력 차단";
        toggle.ShortcutKeyDisplayString = locked || guard.ShortcutAvailable ? Hotkey : "";
        toggle.Enabled = ready || locked;
        trial.Enabled = preventSleep.Enabled = settings.Enabled = quit.Enabled = !locked && ready;
        settings.Text = credential == null ? "비밀번호 설정…" : "비밀번호 변경…";
        tray.Icon = locked ? active : idle;
        string state = testing && locked ? "15초 시험 중" : locked ? "입력 차단 중" : "대기 중";
        if (locked) state += " · " + SleepStatus();
        tray.Text = $"{Title} · {state}\n{Hotkey}   |   복구 Win + L";
    }

    private string SleepStatus() => !preventSleep.Checked ? "절전 방지 꺼짐"
        : guard.SleepPreventionRequested ? "절전 방지 켜짐" : "절전 방지 요청 실패";

    private bool LoadCredential()
    {
        try
        {
            credential = Credential.Read(Credential.Location);
            return true;
        }
        catch
        {
            MessageBox.Show("설정 파일을 읽을 수 없어 입력 차단을 시작하지 않았습니다.\n" +
                @"%LOCALAPPDATA%\CodexInputGuard\settings.json" +
                "\n파일을 확인하거나 다른 위치로 옮긴 후 비밀번호를 다시 설정하세요.",
                Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }

    private async Task<string?> Verify(Credential saved, string candidate)
    {
        int wait = gate.Remaining(Environment.TickCount64);
        if (wait > 0) return $"{wait}초 후에 다시 시도하세요.";
        bool correct = await Task.Run(() => saved.Verify(candidate));
        if (correct) { gate.Clear(); return null; }
        gate.Failed(Environment.TickCount64);
        return gate.Remaining(Environment.TickCount64) > 0
            ? "5회 틀렸습니다. 30초 후에 다시 시도하세요." : "비밀번호가 일치하지 않습니다.";
    }

    private void Configure()
    {
        if (guard.Active || arm.Enabled) return;
        if (form != null) { form.Activate(); return; }
        if (File.Exists(Credential.Location))
        {
            if (!LoadCredential()) return;
        }
        else credential = null;
        Credential? previous = credential;
        var dialog = new PasswordForm(false, previous != null);
        dialog.Check = async (old, password) =>
        {
            if (previous != null && await Verify(previous, old) is string error) return error;
            var next = await Task.Run(() =>
            {
                var value = Credential.Create(password);
                value.Save(Credential.Location);
                return value;
            });
            credential = next;
            gate.Clear();
            Notify("저장했습니다. " + ShortcutInfo());
            return null;
        };
        ShowForm(dialog);
    }

    private void ShowForm(PasswordForm dialog)
    {
        form = dialog;
        dialog.FormClosed += (_, _) =>
        {
            guard.DialogHandle = guard.PasswordHandle = 0;
            form = null;
            if (!disposed) RefreshMenu();
        };
        RefreshMenu();
        dialog.Show();
        dialog.Activate();
    }

    private void Toggle()
    {
        if (guard.Active) Prompt();
        else RequestLock(false);
    }

    private void RequestLock(bool trialOnly)
    {
        if (guard.Active || arm.Enabled) return;
        if (form != null) { form.Activate(); return; }
        if (!File.Exists(Credential.Location)) { Configure(); return; }
        if (!LoadCredential()) return;
        testing = trialOnly;
        startAt = Environment.TickCount64;
        arm.Start();
        RefreshMenu();
    }

    private void TryStart()
    {
        if (InputGuard.KeysDown())
        {
            if (Environment.TickCount64 - startAt < 3000) return;
            arm.Stop();
            RefreshMenu();
            Notify("눌린 키나 마우스 버튼이 있어 차단을 취소했습니다.");
            return;
        }
        arm.Stop();
        try
        {
            guard.Start(testing, preventSleep: preventSleep.Checked);
            RefreshMenu();
            Notify((testing ? "15초 동안 시험합니다." : "입력을 차단했습니다.") +
                   $"  {SleepStatus()}\n해제 {Hotkey}  ·  비상 복구 Win + L");
        }
        catch (Win32Exception error)
        {
            RefreshMenu();
            Notify($"입력 차단을 시작하지 못했습니다. Windows 오류 {error.NativeErrorCode}");
        }
    }

    private void Prompt()
    {
        if (!guard.Active || credential == null) return;
        if (form != null) { form.Activate(); return; }
        var saved = credential;
        var dialog = new PasswordForm(true, false);
        dialog.Check = async (_, candidate) =>
        {
            var error = await Verify(saved, candidate);
            if (error == null && !disposed && guard.Active && form == dialog)
                guard.Stop("입력 차단을 해제했습니다.");
            return error;
        };
        // Keep global input blocked even when desktop automation moves focus elsewhere.
        dialog.Deactivate += (_, _) =>
        {
            if (!dialog.IsDisposed && dialog.Visible)
                dialog.BeginInvoke(() => { if (form == dialog && !dialog.ContainsFocus) dialog.Close(); });
        };
        ShowForm(dialog);
        guard.DialogHandle = dialog.Handle;
        guard.PasswordHandle = dialog.PasswordHandle;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            Application.Idle -= FirstRun;
            guard.Dispose();
            arm.Dispose();
            form?.Dispose();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            idle.Dispose();
            active.Dispose();
        }
        base.Dispose(disposing);
    }
}
