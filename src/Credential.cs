using System.Security.Cryptography;
using System.Text.Json;

namespace CodexInputGuard;

internal sealed record Credential(byte[] Salt, byte[] Hash, int Iterations)
{
    private const int Rounds = 600_000;
    internal static readonly string Location = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CodexInputGuard", "settings.json");

    internal static bool Valid(string candidate) =>
        candidate.Length is >= 8 and <= 64 && !string.IsNullOrWhiteSpace(candidate)
        && candidate.All(c => c is >= ' ' and <= '~');

    internal static Credential Create(string password)
    {
        if (!Valid(password)) throw new ArgumentException("비밀번호 형식을 확인하세요.");
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        return new(salt, Derive(password, salt), Rounds);
    }

    private static byte[] Derive(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, Rounds, HashAlgorithmName.SHA256, 32);

    internal bool Verify(string password)
    {
        byte[] computed = Derive(password, Salt);
        try { return CryptographicOperations.FixedTimeEquals(computed, Hash); }
        finally { CryptographicOperations.ZeroMemory(computed); }
    }

    internal void Save(string path)
    {
        string directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, Path.GetRandomFileName());
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, this);
                file.Flush(true);
            }
            File.Move(temporary, path, true);
        }
        finally { File.Delete(temporary); }
    }

    internal static Credential Read(string path)
    {
        if (new FileInfo(path).Length > 4096) throw new InvalidDataException();
        var credential = JsonSerializer.Deserialize<Credential>(File.ReadAllBytes(path));
        return credential is { Iterations: Rounds, Salt.Length: 16, Hash.Length: 32 }
            ? credential : throw new InvalidDataException();
    }
}

internal sealed class RetryGate
{
    private int failures;
    private long until;
    internal int Remaining(long now) => (int)Math.Max(0, (until - now + 999) / 1000);
    internal void Failed(long now)
    {
        if (++failures >= 5) { until = now + 30_000; failures = 0; }
    }
    internal void Clear() { until = 0; failures = 0; }
}
