using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace CodexInputGuard;

internal enum PowerRequestType { DisplayRequired = 0, SystemRequired = 1 }

/// <summary>One Windows request with its own handle, independent of the power plan.</summary>
internal sealed class PowerRequest : IDisposable
{
    private readonly PowerRequestType type;
    private readonly SafeFileHandle handle;

    // REASON_CONTEXT's union is sized for the larger, detailed reason on both 32- and 64-bit Windows.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ReasonContext
    {
        public uint Version, Flags;
        [MarshalAs(UnmanagedType.LPWStr)] public string Reason;
        private uint reservedId, reservedCount;
        private nint reservedStrings;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern SafeFileHandle PowerCreateRequest(ref ReasonContext context);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool PowerSetRequest(SafeFileHandle request, PowerRequestType type);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool PowerClearRequest(SafeFileHandle request, PowerRequestType type);

    private PowerRequest(SafeFileHandle handle, PowerRequestType type) =>
        (this.handle, this.type) = (handle, type);

    internal static PowerRequest? TryCreate(PowerRequestType type)
    {
        var context = new ReasonContext
        {
            Version = 0,
            Flags = 1, // POWER_REQUEST_CONTEXT_SIMPLE_STRING
            Reason = "Codex Input Guard: desktop automation is in progress."
        };
        SafeFileHandle handle = PowerCreateRequest(ref context);
        if (!handle.IsInvalid && PowerSetRequest(handle, type)) return new(handle, type);
        handle.Dispose();
        return null;
    }

    public void Dispose()
    {
        if (handle.IsClosed) return;
        try { PowerClearRequest(handle, type); }
        finally { handle.Dispose(); }
    }
}
