using System.Runtime.InteropServices;
using System.Text;

namespace GameClear.Native;

/// <summary>Window handling by process id. Window titles and contents are never read.</summary>
public static class WindowApi
{
    delegate bool EnumProc(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll", SetLastError = true)] static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

    public static List<IntPtr> VisibleWindows(IReadOnlySet<int> pids)
    {
        var result = new List<IntPtr>();
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out var pid);
            // Cloaked windows (other virtual desktop, suspended store apps) report visible but are not.
            if (pids.Contains(pid) && IsWindowVisible(window) &&
                !(DwmGetWindowAttribute(window, 14, out var cloaked, sizeof(int)) == 0 && cloaked != 0))
                result.Add(window);
            return true;
        }, IntPtr.Zero);
        return result;
    }

    public static bool IsTopLevel(IntPtr window) => GetWindow(window, 4) == IntPtr.Zero;

    /// <summary>WM_CLOSE, the same as clicking the close button. Returns the Win32 error, or 0.</summary>
    public static int Close(IntPtr window) => PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero) ? 0 : Marshal.GetLastWin32Error();
}

/// <summary>
/// Windows Restart Manager: the mechanism installers use to ask programs to exit, including tray programs.
/// It is called without the force flag, so an application that refuses stays open.
/// </summary>
public static class RestartManager
{
    [StructLayout(LayoutKind.Sequential)]
    struct UniqueProcess { public int Pid; public uint StartLow, StartHigh; }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmStartSession(out uint session, int flags, StringBuilder key);
    [DllImport("rstrtmgr.dll")] static extern int RmEndSession(uint session);
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    static extern int RmRegisterResources(uint session, uint files, string[]? fileNames, uint apps, UniqueProcess[] processes,
        uint services, string[]? serviceNames);
    [DllImport("rstrtmgr.dll")] static extern int RmShutdown(uint session, uint flags, IntPtr status);

    public static int RequestShutdown(IEnumerable<(int Pid, long StartTime)> processes)
    {
        var targets = processes
            .Select(p => new UniqueProcess { Pid = p.Pid, StartLow = (uint)p.StartTime, StartHigh = (uint)(p.StartTime >> 32) })
            .ToArray();
        var error = RmStartSession(out var session, 0, new StringBuilder(64));
        if (error != 0) return error;
        try
        {
            error = RmRegisterResources(session, 0, null, (uint)targets.Length, targets, 0, null);
            return error != 0 ? error : RmShutdown(session, 0, IntPtr.Zero);
        }
        finally { RmEndSession(session); }
    }
}

public static class ShellApi
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FileInfoData
    {
        public IntPtr Icon;
        public int IconIndex;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(string path, uint attributes, ref FileInfoData info, int size, uint flags);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);

    /// <summary>The caller owns the icon and must call DestroyIcon.</summary>
    public static IntPtr FileIcon(string path)
    {
        var info = new FileInfoData();
        SHGetFileInfo(path, 0, ref info, Marshal.SizeOf<FileInfoData>(), 0x100);
        return info.Icon;
    }
}

public static class TrayApi
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct NotifyIconData
    {
        public int Size;
        public IntPtr Window;
        public int Id, Flags, CallbackMessage;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public int State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public int Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public int InfoFlags;
        public Guid Guid;
        public IntPtr BalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern bool Shell_NotifyIcon(int message, ref NotifyIconData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int ExtractIconEx(string file, int index, IntPtr[]? large, IntPtr[] small, int count);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr window, int id);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
