namespace CodexInputGuard;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args is [TouchpadSession.WorkerArgument])
        {
            Environment.ExitCode = TouchpadSession.RunWorker();
            return;
        }
        ApplicationConfiguration.Initialize();
        using var instance = new Mutex(true, @"Local\CodexInputGuard_853AD9C1", out bool first);
        if (!first)
        {
            MessageBox.Show("이미 실행 중입니다. 작업 표시줄의 숨겨진 아이콘을 확인하세요.\n차단 및 해제 단축키는 Ctrl + Alt + F9입니다.", "Codex Input Guard");
            return;
        }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, _) => Environment.Exit(1);
        using var context = new TrayApp();
        Application.Run(context);
    }
}
