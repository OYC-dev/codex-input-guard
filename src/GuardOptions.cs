using System.Text.Json;

namespace CodexInputGuard;

internal sealed class GuardOptions : IDisposable
{
    // Older files lack one or both of the trailing preferences.
    private sealed record Preferences(bool PreventSleep = true, bool PreventDisplayOff = true, bool PauseTouchpad = true);

    internal ToolStripMenuItem Sleep { get; } = new("차단 중 자동 절전 방지");
    internal ToolStripMenuItem Display { get; } = new("차단 중 화면 꺼짐 방지");
    internal ToolStripMenuItem Touchpad { get; } = new("차단 중 정밀 터치패드 일시 중지");

    internal GuardOptions(string path, Action<string> warn)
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
            warn("옵션을 읽지 못해 기본값인 켜짐을 사용합니다.");
        }

        Apply(values);
        Sleep.Click += (_, _) => Save(values with { PreventSleep = !values.PreventSleep });
        Display.Click += (_, _) => Save(values with { PreventDisplayOff = !values.PreventDisplayOff });
        Touchpad.Click += (_, _) => Save(values with { PauseTouchpad = !values.PauseTouchpad });

        void Apply(Preferences next)
        {
            values = next;
            Sleep.Checked = next.PreventSleep;
            Display.Checked = next.PreventDisplayOff;
            Touchpad.Checked = next.PauseTouchpad;
        }

        void Save(Preferences next)
        {
            try
            {
                LocalJson.Save(path, next);
                Apply(next);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                warn("옵션을 저장하지 못해 이전 설정을 유지합니다.");
            }
        }
    }

    public void Dispose()
    {
        Sleep.Dispose();
        Display.Dispose();
        Touchpad.Dispose();
    }
}
