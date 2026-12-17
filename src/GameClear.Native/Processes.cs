using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace GameClear.Native;

public readonly record struct RawProcess(
    int Pid, int ParentPid, int SessionId, long StartTime, string Name, long PrivateWorkingSet, long CpuTicks);

public sealed record ProcessSecurity(string? Path, string? OwnerSid, bool IsCritical, bool IsProtected, bool Failed);

public sealed class SafeKernelHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public SafeKernelHandle() : base(true) { }
    protected override bool ReleaseHandle() => Kernel.CloseHandle(handle);
}

internal static class Kernel
{
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern SafeKernelHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern bool QueryFullProcessImageName(SafeKernelHandle process, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool GetProcessTimes(SafeKernelHandle process, out long creation, out long exit, out long kernel, out long user);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool IsProcessCritical(SafeKernelHandle process, out bool critical);
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool GetProcessInformation(SafeKernelHandle process, int infoClass, out uint level, int size);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool TerminateProcess(SafeKernelHandle process, uint exitCode);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern uint WaitForSingleObject(SafeKernelHandle process, uint milliseconds);
    [DllImport("advapi32.dll", SetLastError = true)]
    internal static extern bool OpenProcessToken(SafeKernelHandle process, uint access, out SafeKernelHandle token);
    [DllImport("ntdll.dll")] internal static extern int NtQuerySystemInformation(int infoClass, IntPtr buffer, int length, out int needed);
}

public static class ProcessApi
{
    const uint QueryLimited = 0x1000, TerminateAccess = 0x0001, Synchronize = 0x00100000, TokenQuery = 0x0008;

    /// <summary>One system call for every process; opens no process handles.</summary>
    public static unsafe List<RawProcess> Enumerate()
    {
        var size = 512 * 1024;
        while (true)
        {
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                var status = Kernel.NtQuerySystemInformation(5, buffer, size, out var needed);
                if (status == unchecked((int)0xC0000004)) { size = Math.Max(needed + 64 * 1024, size * 2); continue; }
                if (status < 0) throw new InvalidOperationException($"Process enumeration failed (0x{status:X8}).");

                // Offsets of SYSTEM_PROCESS_INFORMATION on 64-bit Windows.
                var list = new List<RawProcess>(256);
                var entry = (byte*)buffer;
                while (true)
                {
                    var nameLength = *(ushort*)(entry + 56);
                    var namePointer = *(char**)(entry + 64);
                    list.Add(new RawProcess(
                        (int)*(long*)(entry + 80),
                        (int)*(long*)(entry + 88),
                        *(int*)(entry + 100),
                        *(long*)(entry + 32),
                        namePointer == null ? "" : new string(namePointer, 0, nameLength / 2),
                        *(long*)(entry + 8),
                        *(long*)(entry + 40) + *(long*)(entry + 48)));
                    var next = *(uint*)entry;
                    if (next == 0) return list;
                    entry += next;
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }

    /// <summary>Reads security facts with the least access possible. Any failure is reported, never guessed.</summary>
    public static ProcessSecurity Inspect(int pid, long startTime)
    {
        using var process = Kernel.OpenProcess(QueryLimited, false, pid);
        if (process.IsInvalid || !Matches(process, startTime)) return new(null, null, false, false, true);

        var failed = false;
        var path = ImagePath(process);

        string? sid = null;
        if (Kernel.OpenProcessToken(process, TokenQuery, out var token))
            using (token)
            {
                try
                {
                    using var identity = new WindowsIdentity(token.DangerousGetHandle());
                    sid = identity.User?.Value;
                }
                catch (Exception e) when (e is ArgumentException or System.Security.SecurityException or UnauthorizedAccessException) { }
            }

        failed |= !Kernel.IsProcessCritical(process, out var critical);
        // ProcessProtectionLevelInfo; 0xFFFFFFFE is PROTECTION_LEVEL_NONE.
        failed |= !Kernel.GetProcessInformation(process, 7, out var level, sizeof(uint));
        return new(path, sid, critical, level != 0xFFFFFFFE, failed || path is null || sid is null);
    }

    static string? ImagePath(SafeKernelHandle process)
    {
        var text = new StringBuilder(1024);
        var length = text.Capacity;
        return Kernel.QueryFullProcessImageName(process, 0, text, ref length) ? text.ToString() : null;
    }

    static bool Matches(SafeKernelHandle process, long startTime) =>
        Kernel.GetProcessTimes(process, out var created, out _, out _, out _) && created == startTime;

    public static bool IsRunning(int pid, long startTime)
    {
        using var process = Kernel.OpenProcess(QueryLimited | Synchronize, false, pid);
        if (process.IsInvalid) return Marshal.GetLastWin32Error() == 5; // access denied: it still exists
        return Matches(process, startTime) && Kernel.WaitForSingleObject(process, 0) == 258;
    }

    public enum TerminateResult { Done, Gone, Denied }

    /// <summary>Verifies identity and terminates through the same handle, so a reused PID cannot be hit.</summary>
    public static TerminateResult Terminate(int pid, long startTime)
    {
        using var process = Kernel.OpenProcess(QueryLimited | TerminateAccess, false, pid);
        if (process.IsInvalid) return Marshal.GetLastWin32Error() == 5 ? TerminateResult.Denied : TerminateResult.Gone;
        if (!Matches(process, startTime)) return TerminateResult.Gone;
        return Kernel.TerminateProcess(process, 1) ? TerminateResult.Done : TerminateResult.Denied;
    }
}
