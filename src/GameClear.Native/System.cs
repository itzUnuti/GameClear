using System.ComponentModel;
using System.Runtime.InteropServices;

namespace GameClear.Native;

public static class SystemApi
{
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, Extended;
    }

    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    public static (long Total, long Available) Memory()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref status)) throw new Win32Exception();
        return ((long)status.TotalPhysical, (long)status.AvailablePhysical);
    }

    /// <summary>Total and idle processor time; kernel time includes idle time.</summary>
    public static (long Idle, long Total) CpuTimes() =>
        GetSystemTimes(out var idle, out var kernel, out var user) ? (idle, kernel + user) : (0, 0);
}

public static class ServiceApi
{
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr OpenSCManager(string? machine, string? database, uint access);
    [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr handle);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool EnumServicesStatusEx(IntPtr manager, int level, uint type, uint state, IntPtr buffer, int size,
        out int needed, out int count, ref int resume, string? group);

    [StructLayout(LayoutKind.Sequential)]
    struct ServiceEntry
    {
        public IntPtr Name, DisplayName;
        public uint Type, State, Controls, Win32Exit, SpecificExit, CheckPoint, WaitHint;
        public int ProcessId;
        public uint Flags;
    }

    /// <summary>Process ids hosting a running service. Returns null if Windows will not say.</summary>
    public static HashSet<int>? ServiceProcessIds()
    {
        var manager = OpenSCManager(null, null, 0x0004); // enumerate only
        if (manager == IntPtr.Zero) return null;
        try
        {
            var result = new HashSet<int>();
            var resume = 0;
            const int size = 64 * 1024;
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                while (true)
                {
                    var complete = EnumServicesStatusEx(manager, 0, 0x30, 1, buffer, size, out _, out var count, ref resume, null);
                    if (!complete && Marshal.GetLastWin32Error() != 234) return null;
                    for (var i = 0; i < count; i++)
                        result.Add(Marshal.PtrToStructure<ServiceEntry>(buffer + i * Marshal.SizeOf<ServiceEntry>()).ProcessId);
                    if (complete) return result;
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        finally { CloseServiceHandle(manager); }
    }
}

public static class SignatureApi
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FileInfoData { public int Size; public string Path; public IntPtr File, KnownSubject; }

    [StructLayout(LayoutKind.Sequential)]
    struct TrustData
    {
        public int Size;
        public IntPtr PolicyCallbackData, SipClientData;
        public uint UiChoice, RevocationChecks, UnionChoice;
        public IntPtr File;
        public uint StateAction;
        public IntPtr StateData, UrlReference;
        public uint ProviderFlags, UiContext;
        public IntPtr SignatureSettings;
    }

    [DllImport("wintrust.dll")] static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);

    public const int NoSignature = unchecked((int)0x800B0100);
    public const int BadDigest = unchecked((int)0x80096010);
    public const int Distrusted = unchecked((int)0x800B0111);

    /// <summary>Embedded Authenticode check using only local caches, so it never touches the network.</summary>
    public static int Verify(string path)
    {
        var file = new FileInfoData { Size = Marshal.SizeOf<FileInfoData>(), Path = path };
        var pointer = Marshal.AllocHGlobal(file.Size);
        try
        {
            Marshal.StructureToPtr(file, pointer, false);
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            var data = new TrustData
            {
                Size = Marshal.SizeOf<TrustData>(), UiChoice = 2, UnionChoice = 1, File = pointer,
                StateAction = 1, ProviderFlags = 0x1000
            };
            var result = WinVerifyTrust(new IntPtr(-1), ref action, ref data);
            data.StateAction = 2;
            WinVerifyTrust(new IntPtr(-1), ref action, ref data);
            return result;
        }
        finally
        {
            Marshal.DestroyStructure<FileInfoData>(pointer);
            Marshal.FreeHGlobal(pointer);
        }
    }
}
