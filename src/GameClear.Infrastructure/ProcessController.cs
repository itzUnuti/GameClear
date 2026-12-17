using System.ComponentModel;
using System.Diagnostics;
using GameClear.Core;
using GameClear.Native;
using Microsoft.Win32;

namespace GameClear.Infrastructure;

public sealed class WindowsProcessController : IProcessController
{
    // Restart Manager sessions are serialised; each one can take a while.
    readonly SemaphoreSlim shutdownGate = new(1, 1);

    static HashSet<int> Pids(IEnumerable<ProcessInfo> processes) => processes.Select(p => p.Pid).ToHashSet();

    public CloseRequest CloseWindows(IReadOnlyList<ProcessInfo> processes)
    {
        var windows = WindowApi.VisibleWindows(Pids(processes.Where(IsRunning))).Where(WindowApi.IsTopLevel).ToList();
        if (windows.Count == 0) return CloseRequest.NoChannel;
        var errors = windows.Select(WindowApi.Close).ToList();
        if (errors.Contains(0)) return CloseRequest.Sent;
        return errors.Contains(5) ? CloseRequest.AccessDenied : CloseRequest.Gone;
    }

    public async Task<CloseRequest> RequestShutdownAsync(IReadOnlyList<ProcessInfo> processes, CancellationToken token)
    {
        await shutdownGate.WaitAsync(token);
        var request = Task.Run(() =>
        {
            try { return RestartManager.RequestShutdown(processes.Where(IsRunning).Select(p => (p.Pid, p.StartTime))); }
            finally { shutdownGate.Release(); }
        }, CancellationToken.None);
        // Windows may take 30 s or more to give up on a silent process; do not hold the report for that long.
        if (await Task.WhenAny(request, Task.Delay(TimeSpan.FromSeconds(8), token)) != request) return CloseRequest.Sent;
        return await request switch
        {
            0 => CloseRequest.Sent,
            5 => CloseRequest.AccessDenied,
            _ => CloseRequest.Blocked
        };
    }

    public bool HasVisibleWindows(IReadOnlyList<ProcessInfo> processes) => WindowApi.VisibleWindows(Pids(processes)).Count > 0;

    public bool IsRunning(ProcessInfo process) => ProcessApi.IsRunning(process.Pid, process.StartTime);

    public CloseRequest Terminate(ProcessInfo process) => ProcessApi.Terminate(process.Pid, process.StartTime) switch
    {
        ProcessApi.TerminateResult.Done => CloseRequest.Sent,
        ProcessApi.TerminateResult.Gone => CloseRequest.Gone,
        _ => CloseRequest.AccessDenied
    };
}

public sealed class WindowsLauncher : ILauncher
{
    public bool Exists(string path) => File.Exists(path);
    public string SignerOf(string path, out SignatureState state) => WindowsProcessSource.Signer(path, out state);
    public string Sha256(string path) => FileHash.Sha256(path);

    public bool Launch(string path)
    {
        try
        {
            // No arguments, and no "runas": the program starts with the current user's ordinary rights.
            using var process = Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path)!
            });
            return true;
        }
        catch (Exception e) when (e is Win32Exception or FileNotFoundException) { return false; }
    }
}

public static class StartupRegistration
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool Set(bool enabled)
    {
        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(Key);
            if (enabled) run.SetValue("GameClear", $"\"{Environment.ProcessPath}\" --minimized");
            else run.DeleteValue("GameClear", false);
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { return false; }
    }
}

public static class AppPaths
{
    /// <summary>GAMECLEAR_DATA redirects storage, used by benchmarks so they never touch real settings.</summary>
    public static string Data =>
        Environment.GetEnvironmentVariable("GAMECLEAR_DATA") is { Length: > 0 } custom ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameClear");
}
