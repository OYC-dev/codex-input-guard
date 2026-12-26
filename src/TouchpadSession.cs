using System.ComponentModel;
using System.Diagnostics;

namespace CodexInputGuard;

/// <summary>
/// Run the temporary touchpad changes outside the UI/hook thread. The anonymous input
/// pipe closes even if the tray process crashes. The helper never installs hooks.
/// </summary>
internal sealed class TouchpadSession : IDisposable
{
    internal const string WorkerArgument = "--touchpad-session";
    private readonly Process process;
    private bool stopping;

    private TouchpadSession(Process process) => this.process = process;

    internal static TouchpadSession? Start()
    {
        string? path = Environment.ProcessPath;
        if (path == null) return null;
        var info = new ProcessStartInfo(path)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true
        };
        if (Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
        info.ArgumentList.Add(WorkerArgument);
        try
        {
            return Process.Start(info) is { } child ? new TouchpadSession(child) : null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }

    internal async Task<bool> Observe(Action<PadStatus> report)
    {
        try
        {
            // The trial may already have expired while a cold single-file build was starting.
            if (await process.StandardOutput.ReadLineAsync() == "ready" && !stopping)
            {
                process.StandardInput.WriteLine("pause");
                process.StandardInput.Flush();
            }
            while (await process.StandardOutput.ReadLineAsync() is { } line)
                if (!stopping && Enum.TryParse<PadStatus>(line, out var status)) report(status);
            await process.WaitForExitAsync();
            return stopping && process.ExitCode == 0;
        }
        catch (IOException) { return false; }
    }

    internal void Stop()
    {
        if (stopping) return;
        stopping = true;
        try { process.StandardInput.Close(); }
        catch (IOException) { }
    }

    public void Dispose()
    {
        Stop();
        process.Dispose();
    }

    internal static int RunWorker()
    {
        if (!Console.IsInputRedirected || !Console.IsOutputRedirected) return 1;
        using var owner = new Mutex(true, @"Local\CodexInputGuard_Touchpad_853AD9C1", out bool first);
        if (!first) return 1;
        Console.WriteLine("ready");
        if (Console.ReadLine() != "pause") return 0;
        var pause = new TouchpadPause(new PrecisionTouchpad());
        bool restored;
        try
        {
            var stop = Task.Run(() =>
            {
                try { Console.ReadLine(); }
                catch (IOException) { /* A broken pipe is also a stop request. */ }
            });
            PadStatus? last = null;
            while (!stop.IsCompleted)
            {
                var status = pause.Update();
                if (status != last)
                {
                    Console.WriteLine(status);
                    last = status;
                }
                if (stop.Wait(300)) break;
            }
        }
        catch (IOException) { /* The parent disappeared. */ }
        finally { restored = pause.Restore(); }
        return restored ? 0 : 1;
    }
}
