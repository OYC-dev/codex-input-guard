using System.Text.Json;

namespace CodexInputGuard;

internal sealed class SleepMenuItem : ToolStripMenuItem
{
    private sealed record Preferences(bool PreventSleep = true);

    internal SleepMenuItem(string path, Action<string> warn) : base("차단 중 자동 절전 방지")
    {
        Checked = true;
        try
        {
            if (File.Exists(path))
            {
                if (new FileInfo(path).Length > 4096) throw new JsonException();
                Checked = JsonSerializer.Deserialize<Preferences>(File.ReadAllBytes(path))?.PreventSleep
                    ?? throw new JsonException();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            warn("절전 설정을 읽지 못해 기본값인 켜짐을 사용합니다.");
        }

        Click += (_, _) =>
        {
            try
            {
                // Update the check mark only after the preference was saved.
                LocalJson.Save(path, new Preferences(!Checked));
                Checked = !Checked;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                warn("절전 설정을 저장하지 못해 이전 설정을 유지합니다.");
            }
        };
    }
}
