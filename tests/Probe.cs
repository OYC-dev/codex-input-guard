using CodexInputGuard;

// A bounded integration check. Hooks apply only to this window, never to other programs.
internal sealed class Probe : Form
{
    private readonly InputGuard guard = new();
    private readonly InputReadiness arm = new(Native.GetAsyncKeyState);
    private readonly Label state = new() { AutoSize = true, Left = 20, Top = 16 };
    private readonly TextBox input = new() { Left = 20, Top = 62, Width = 400 };
    private readonly Button start = new() { Left = 20, Top = 114, Width = 220, Height = 44, Text = "Start 15 second trial" };
    private readonly System.Windows.Forms.Timer close = new() { Interval = 120_000 };
    private int clicks;

    internal Probe()
    {
        SuspendLayout();
        Text = "Guard integration check";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(460, 190);
        Font = new Font("Segoe UI", 11);
        Controls.AddRange([state, input, start]);
        start.Click += (_, _) =>
        {
            arm.Start();
            RefreshState();
        };
        arm.Ready += () =>
        {
            guard.Start(true, Handle);
            input.Clear();
            input.Focus();
            clicks = 0;
            RefreshState();
        };
        guard.Stopped += _ => RefreshState();
        input.MouseClick += (_, _) => { clicks++; RefreshState(); };
        input.TextChanged += (_, _) => RefreshState();
        close.Tick += (_, _) => Close();
        close.Start();
        RefreshState();
        ResumeLayout(true);
    }

    private void RefreshState()
    {
        state.Text = $"{(guard.Active ? "FILTER ON" : "FILTER OFF")}    Clicks {clicks}    Characters {input.TextLength}";
        start.Enabled = !guard.Active && !arm.Enabled;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { arm.Dispose(); guard.Dispose(); close.Dispose(); }
        base.Dispose(disposing);
    }
}
