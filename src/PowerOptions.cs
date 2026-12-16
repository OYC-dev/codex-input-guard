using System.Text.Json;

namespace CodexInputGuard;

internal sealed class PowerOptions : IDisposable
{
    // The display option is absent from v1.1 preferences. Preserve the existing sleep choice.
    private sealed record Preferences(bool PreventSleep = true, bool PreventDisplayOff = true);

    internal ToolStripMenuItem Sleep { get; } = new("차단 중 자동 절전 방지");
    internal ToolStripMenuItem Display { get; } = new("차단 중 화면 꺼짐 방지");

    internal PowerOptions(string path, Action<string> warn)
    {
        var values = new Preferences();
        try
        {
            if (File.Exists(path))
            {
                if (new FileInfo(path).Length > 4096) throw new JsonException();
                values = JsonSerializer.Deserialize<Preferences>(File.ReadAllBytes(path)) ?? throw new JsonException();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            warn("전원 설정을 읽지 못해 두 옵션의 기본값인 켜짐을 사용합니다.");
        }

        Sleep.Checked = values.PreventSleep;
        Display.Checked = values.PreventDisplayOff;
        Sleep.Click += (_, _) => Save(new Preferences(!Sleep.Checked, Display.Checked));
        Display.Click += (_, _) => Save(new Preferences(Sleep.Checked, !Display.Checked));

        void Save(Preferences next)
        {
            try
            {
                LocalJson.Save(path, next);
                Sleep.Checked = next.PreventSleep;
                Display.Checked = next.PreventDisplayOff;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                warn("전원 설정을 저장하지 못해 이전 설정을 유지합니다.");
            }
        }
    }

    public void Dispose()
    {
        Sleep.Dispose();
        Display.Dispose();
    }
}
