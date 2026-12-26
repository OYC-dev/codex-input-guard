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
    private readonly GuardOptions options;
    private TouchpadSession? pad;
    private PadStatus padStatus;
    private bool recoveringFocus;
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
        options = new GuardOptions(preferences, Notify);
        menu.Items.AddRange(new ToolStripItem[] { toggle, trial, new ToolStripSeparator(),
            options.Touchpad, options.Sleep, options.Display, settings, new ToolStripSeparator(), quit });
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (_, _) => Toggle();
        guard.LockRequested += () => RequestLock(false);
        guard.PromptRequested += Prompt;
        guard.CancelRequested += () => { if (guard.Active) form?.Close(); };
        guard.WindowsLockFailed += () => Notify("Windows 잠금 요청에 실패했습니다. Ctrl + Alt + Delete를 사용하세요.");
        guard.Stopped += reason =>
        {
            pad?.Stop();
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
        bool ready = form == null && !arm.Enabled && pad == null;
        toggle.Text = locked ? "비밀번호로 해제…" : "입력 차단";
        toggle.ShortcutKeyDisplayString = locked || guard.ShortcutAvailable ? Hotkey : "";
        toggle.Enabled = ready || locked;
        trial.Enabled = options.Touchpad.Enabled = options.Sleep.Enabled = options.Display.Enabled =
            settings.Enabled = !locked && ready;
        quit.Enabled = !locked && form == null && !arm.Enabled;
        settings.Text = credential == null ? "비밀번호 설정…" : "비밀번호 변경…";
        tray.Icon = locked ? active : idle;
        string state = testing && locked ? "15초 시험 중" : locked ? "입력 차단 중" : "대기 중";
        tray.Text = locked ? $"{state} · {PadInfo()}\n{PowerStatus()}\n{Hotkey}  |  복구 Win + L"
            : $"{Title} · {state}\n{Hotkey}  |  복구 Win + L";
    }

    private string PadInfo() => recoveringFocus ? "터치패드 일시 허용" : padStatus switch
    {
        PadStatus.Disabled => "터치패드 꺼짐",
        PadStatus.Inactive => "터치패드 일시 중지",
        PadStatus.Active or PadStatus.Failed => "터치패드 차단 실패",
        PadStatus.Absent => "정밀 터치패드 없음",
        PadStatus.Unsupported => "터치패드 제어 미지원",
        PadStatus.Starting => "터치패드 확인 중",
        _ => "터치패드 옵션 꺼짐"
    };

    private void ShowPadStatus(PadStatus status)
    {
        if (disposed || !guard.Active || recoveringFocus) return;
        padStatus = status;
        RefreshMenu();
        Notify((testing ? "15초 차단 시험 중" : "키보드·마우스 차단 중") + $" · {PadInfo()}\n" +
            $"{PowerStatus()}\n해제 {Hotkey}  ·  비상 복구 Win + L");
    }

    // Only the real tray guard can change the touchpad. Scoped test windows never do.
    private async Task StartTouchpad()
    {
        if (!options.Touchpad.Checked) { ShowPadStatus(PadStatus.Off); return; }
        var status = TouchpadPause.Describe(new PrecisionTouchpad().Read());
        if (status is PadStatus.Unsupported or PadStatus.Absent or PadStatus.Disabled)
        {
            ShowPadStatus(status);
            return;
        }
        pad = TouchpadSession.Start();
        if (pad == null) { ShowPadStatus(PadStatus.Failed); return; }
        padStatus = PadStatus.Starting;
        RefreshMenu();
        bool restored;
        try { restored = await pad.Observe(ShowPadStatus); }
        finally
        {
            pad.Dispose();
            pad = null;
        }
        if (disposed) return;
        if (!restored)
        {
            padStatus = PadStatus.Failed;
            Notify("터치패드 상태를 확인할 수 없습니다. Windows 설정 → Bluetooth 및 장치 → 터치패드를 확인하세요.");
        }
        else if (guard.Active && !recoveringFocus)
            _ = StartTouchpad(); // The prompt closed while the touchpad was still being restored.
        RefreshMenu();
    }

    private string PowerStatus()
    {
        static string Status(bool enabled, bool accepted) => !enabled ? "꺼짐" : accepted ? "켜짐" : "실패";
        return $"절전 방지 {Status(options.Sleep.Checked, guard.SleepPreventionRequested)} · " +
            $"화면 유지 {Status(options.Display.Checked, guard.DisplayRequested)}";
    }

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
            guard.SetPrompt(null);
            form = null;
            if (recoveringFocus)
            {
                recoveringFocus = false;
                if (!disposed && guard.Active && pad == null) _ = StartTouchpad();
            }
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
        if (pad != null) { Notify("터치패드를 복원하고 있습니다. 잠시 후 다시 시도하세요."); return; }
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
            guard.Start(testing, preventSleep: options.Sleep.Checked, preventDisplayOff: options.Display.Checked);
            _ = StartTouchpad();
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
        if (form != null)
        {
            guard.SetPrompt(form);
            form.RefocusPassword();
            if (pad != null && form.UnlockField != 0 && !form.PasswordFocused)
            {
                recoveringFocus = true;
                pad.Stop();
                RefreshMenu();
                Notify("입력칸을 클릭할 수 있도록 해제 창이 열려 있는 동안 터치패드를 복원합니다.");
            }
            return;
        }
        var saved = credential;
        var dialog = new PasswordForm(true, false);
        dialog.Check = async (_, candidate) =>
        {
            var error = await Verify(saved, candidate);
            if (error == null && !disposed && guard.Active && form == dialog)
                guard.Stop("입력 차단을 해제했습니다.");
            return error;
        };
        guard.SetPrompt(dialog);
        ShowForm(dialog);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            Application.Idle -= FirstRun;
            guard.Dispose();
            pad?.Stop();
            arm.Dispose();
            form?.Dispose();
            tray.Visible = false;
            tray.Dispose();
            options.Dispose();
            menu.Dispose();
            idle.Dispose();
            active.Dispose();
        }
        base.Dispose(disposing);
    }
}
