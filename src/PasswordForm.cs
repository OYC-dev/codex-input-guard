namespace CodexInputGuard;

internal sealed class PasswordForm : Form
{
    private readonly TextBox password, confirm;
    private readonly TextBox? current;
    private readonly Label status, instruction;
    private const string TypeHint = "비밀번호를 입력하고 Enter를 누르세요.  Esc로 취소합니다.";
    private readonly Button submit, dismiss;
    private readonly bool unlock;
    private bool busy;
    private readonly Icon logo;
    private static readonly Color Teal = Color.FromArgb(0, 103, 99);
    private static readonly Color Ink = Color.FromArgb(28, 41, 53);
    private static readonly Color Muted = Color.FromArgb(73, 91, 104);

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, string, Task<string?>>? Check { get; set; }
    // Read the current HWND on each decision. WinForms can recreate a control handle.
    internal nint UnlockField => unlock && !busy && !IsDisposed && Visible && IsHandleCreated &&
        password.IsHandleCreated && password.Visible && password.Enabled ? password.Handle : 0;
    internal bool PasswordFocused => UnlockField != 0 && Native.GetForegroundWindow() == Handle && password.Focused;

    internal PasswordForm(bool unlocking, bool changing)
    {
        unlock = unlocking;
        SuspendLayout();
        Text = "Codex Input Guard";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = MinimizeBox = false;
        BackColor = Color.White;
        TopMost = unlocking;
        Icon = logo = GuardIcon.Create(unlocking);
        Font = new Font("Malgun Gothic", 10);
        string title = unlocking ? "입력 차단 해제" : changing ? "비밀번호 변경" : "비밀번호 설정";
        AddLabel(title, 24, 20, 420, 40, Ink, 16, true);
        instruction = AddLabel(unlock ? TypeHint
            : "영문, 숫자, 기호를 사용해 8~64자로 설정하세요.", 26, 63, 430, 28, Muted);
        int y = 107;
        if (changing) current = Field("현재 비밀번호", ref y);
        password = Field(unlock ? "앱 비밀번호" : "새 비밀번호", ref y);
        confirm = unlock ? password : Field("새 비밀번호 확인", ref y);
        status = AddLabel("", 26, y - 3, 430, 27, Color.Firebrick, 9.5f);
        y += 34;
        var hint = new Panel { Left = 26, Top = y, Width = 428, Height = 80,
            BackColor = Color.FromArgb(238, 247, 246) };
        Controls.Add(hint);
        AddLabel("차단 및 해제    Ctrl + Alt + F9", 14, 6, 390, 22, Teal, 9.5f, true, hint);
        AddLabel("비상 복구         Win + L로 Windows 잠금 후 다시 로그인", 14, 29, 410, 22, Ink, 9, false, hint);
        AddLabel("화면은 계속 보이며 다른 앱의 자동 입력도 허용됩니다.", 14, 51, 408, 22, Muted, 9, false, hint);
        y += 102;
        dismiss = MakeButton("취소", 216, y, false);
        submit = MakeButton(unlock ? "차단 해제" : "저장", 340, y, true);
        dismiss.Click += (_, _) => Close();
        submit.Click += async (_, _) => await ValidateInput();
        AcceptButton = submit;
        CancelButton = dismiss;
        ClientSize = new Size(480, y + 65);
        ActiveControl = current ?? password;
        if (unlock)
        {
            Shown += (_, _) => RefocusPassword();
            Activated += (_, _) => SelectPassword();
            Deactivate += (_, _) =>
            {
                if (!busy) password.Clear();
                ShowFocusHint(false);
            };
            password.GotFocus += (_, _) => ShowFocusHint(PasswordFocused);
            password.LostFocus += (_, _) => ShowFocusHint(false);
        }
        ResumeLayout(true);
    }

    internal void RefocusPassword()
    {
        if (!unlock || busy || IsDisposed) return;
        Activate();
        SelectPassword();
    }

    private void SelectPassword()
    {
        if (busy || IsDisposed) return;
        ActiveControl = password;
        password.Focus();
        ShowFocusHint(PasswordFocused);
    }

    private void ShowFocusHint(bool focused)
    {
        if (busy || IsDisposed) return;
        instruction.ForeColor = focused ? Muted : Color.Firebrick;
        instruction.Text = focused ? TypeHint : "비밀번호 칸을 클릭하거나 Ctrl + Alt + F9를 다시 누르세요.";
    }

    private Label AddLabel(string text, int x, int y, int width, int height,
        Color color, float size = 10f, bool bold = false, Control? parent = null)
    {
        var label = new Label
        {
            Text = text, Left = x, Top = y, Width = width, Height = height,
            TextAlign = ContentAlignment.MiddleLeft, ForeColor = color, UseMnemonic = false,
            Font = new Font("Malgun Gothic", size, bold ? FontStyle.Bold : FontStyle.Regular)
        };
        (parent ?? this).Controls.Add(label);
        return label;
    }

    private TextBox Field(string caption, ref int y)
    {
        AddLabel(caption, 26, y, 420, 24, Ink, 9.5f, true);
        var box = new TextBox
        {
            Left = 28, Top = y + 28, Width = 424, Font = new Font("Segoe UI", 12),
            UseSystemPasswordChar = true, ShortcutsEnabled = false,
            MaxLength = 64, ImeMode = ImeMode.Disable, AccessibleName = caption
        };
        Controls.Add(box);
        y += 74;
        return box;
    }

    private Button MakeButton(string text, int x, int y, bool primary)
    {
        var button = new Button
        {
            Text = text, Left = x, Top = y, Height = 40, Width = 114,
            FlatStyle = FlatStyle.Flat, BackColor = primary ? Teal : Color.White,
            ForeColor = primary ? Color.White : Ink, Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = primary ? 0 : 1;
        button.FlatAppearance.BorderColor = Color.FromArgb(188, 202, 207);
        Controls.Add(button);
        return button;
    }

    private async Task ValidateInput()
    {
        if (busy || Check == null) return;
        if (!unlock && !Credential.Valid(password.Text))
        {
            status.Text = "영문, 숫자, 기호로 8~64자를 입력하세요.";
            password.Focus();
            return;
        }
        if (password.Text != confirm.Text)
        {
            status.Text = "새 비밀번호가 서로 다릅니다.";
            confirm.Clear();
            confirm.Focus();
            return;
        }
        busy = true;
        submit.Enabled = dismiss.Enabled = false;
        status.Text = "";
        password.ReadOnly = confirm.ReadOnly = true;
        if (current != null) current.ReadOnly = true;
        string? error;
        try { error = await Check(current?.Text ?? "", password.Text); }
        catch { error = "처리하지 못했습니다. 설정 파일의 권한을 확인하세요."; }
        if (IsDisposed) return;
        busy = false;
        if (error == null) { Close(); return; }
        status.Text = error;
        password.ReadOnly = confirm.ReadOnly = false;
        if (current != null) current.ReadOnly = false;
        submit.Enabled = dismiss.Enabled = true;
        (current ?? password).Clear();
        (current ?? password).Focus();
        if (unlock) ShowFocusHint(PasswordFocused);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (busy && !unlock && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) logo?.Dispose();
        base.Dispose(disposing);
    }
}
