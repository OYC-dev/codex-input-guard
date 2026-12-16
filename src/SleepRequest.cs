using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace CodexInputGuard;

/// <summary>A system-only power request. Leave the display timer and power plan alone.</summary>
internal sealed class SleepRequest : IDisposable
{
    private const int SystemRequired = 1;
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
    private static extern bool PowerSetRequest(SafeFileHandle request, int type);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool PowerClearRequest(SafeFileHandle request, int type);

    private SleepRequest(SafeFileHandle handle) => this.handle = handle;

    internal static SleepRequest? TryCreate()
    {
        var context = new ReasonContext
        {
            Version = 0,
            Flags = 1, // POWER_REQUEST_CONTEXT_SIMPLE_STRING
            Reason = "Codex Input Guard: desktop automation is in progress."
        };
        SafeFileHandle handle = PowerCreateRequest(ref context);
        if (!handle.IsInvalid && PowerSetRequest(handle, SystemRequired)) return new(handle);
        handle.Dispose();
        return null;
    }

    public void Dispose()
    {
        if (handle.IsClosed) return;
        try { PowerClearRequest(handle, SystemRequired); }
        finally { handle.Dispose(); }
    }
}
