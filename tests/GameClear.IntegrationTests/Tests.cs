using System.Diagnostics;
using GameClear.Core;
using GameClear.Infrastructure;
using GameClear.Native;

/// <summary>Limits discovery to processes a test started, so no other application can ever be touched.</summary>
sealed class Only(WindowsProcessSource inner, HashSet<int> pids) : IProcessSource
{
    public IReadOnlyList<ProcessInfo> Snapshot() => inner.Snapshot().Where(p => pids.Contains(p.Pid)).ToList();
    public long AvailableMemoryBytes() => inner.AvailableMemoryBytes();
}

public class WindowsTests
{
    static readonly string TestApp = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
        "..", "..", "..", "..", "GameClear.TestApp", "bin", new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name,
        "net10.0-windows", "GameClear.TestApp.exe"));

    static async Task<(CleanupReport Report, Process Target)> Clean(string mode)
    {
        var target = Process.Start(TestApp, mode);
        await Task.Delay(3000);
        var source = new Only(new WindowsProcessSource(), [target.Id]);
        var engine = new ProtectionEngine(WindowsContext.Current());
        var app = AppGrouper.Group(source.Snapshot(), engine).Single();
        Check.Equal(ProtectionReason.None, app.Protection);
        var service = new CleanupService(source, new WindowsProcessController(), engine) { Timeout = TimeSpan.FromSeconds(9) };
        var report = await service.CleanAsync(new Profile { Selections = new() { [app.Id] = false } });
        return (report!, target);
    }

    static void Stop(Process process)
    {
        if (!process.HasExited) process.Kill(); // only ever a process this test started
        process.WaitForExit(5000);
    }

    [Test] public async Task WindowedAppClosesGracefully()
    {
        var (report, target) = await Clean("window");
        try { Check.Equal(CleanupStatus.Closed, report.Results.Single().Status); Check.True(target.HasExited); }
        finally { Stop(target); }
    }

    [Test] public async Task RefusingAppIsLeftRunning()
    {
        var (report, target) = await Clean("refuse");
        try { Check.Equal(CleanupStatus.NeedsAttention, report.Results.Single().Status); Check.True(!target.HasExited); }
        finally { Stop(target); }
    }

    [Test] public async Task TrayAppExitsThroughRestartManager()
    {
        var (report, target) = await Clean("tray");
        try { Check.Equal(CleanupStatus.Closed, report.Results.Single().Status); Check.True(target.HasExited); }
        finally { Stop(target); }
    }

    [Test] public void WindowsAndSelfAreAlwaysProtected()
    {
        var context = WindowsContext.Current();
        var engine = new ProtectionEngine(context);
        var processes = new WindowsProcessSource().Snapshot();
        Check.Equal(ProtectionReason.Self, engine.Classify(processes.Single(p => p.Pid == context.OwnPid)));
        var windows = context.WindowsDirectory + "\\";
        var system = processes.Where(p => p.Pid <= 4 || p.Path is null ||
            p.Path.StartsWith(windows, StringComparison.OrdinalIgnoreCase)).ToList();
        Check.True(system.Count > 5);
        Check.True(system.All(p => engine.Classify(p) != ProtectionReason.None));
        var apps = AppGrouper.Group(processes, engine);
        Console.WriteLine($"  {processes.Count} processes, {apps.Count} applications, {apps.Count(a => !a.IsProtected)} eligible");
    }

    [Test] public void SignaturesAreVerifiedOffline()
    {
        var dotnet = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
        var signer = WindowsProcessSource.Signer(dotnet, out var state);
        Check.Equal(SignatureState.Valid, state);
        Check.True(signer.Contains("Microsoft"), signer);
        WindowsProcessSource.Signer(TestApp, out var unsigned);
        Check.Equal(SignatureState.Unsigned, unsigned);
    }

    [Test] public void StaleStartTimeNeverMatches()
    {
        using var self = Process.GetCurrentProcess();
        var start = self.StartTime.ToFileTimeUtc();
        Check.True(ProcessApi.IsRunning(self.Id, start));
        Check.True(!ProcessApi.IsRunning(self.Id, start - 1));
        Check.Equal(ProcessApi.TerminateResult.Gone, ProcessApi.Terminate(self.Id, start - 1));
    }

    [Test] public void NativeHandlesAreReleased()
    {
        using var self = Process.GetCurrentProcess();
        var start = self.StartTime.ToFileTimeUtc();
        for (var i = 0; i < 20; i++) ProcessApi.Inspect(self.Id, start);
        self.Refresh();
        var before = self.HandleCount;
        for (var i = 0; i < 2000; i++) ProcessApi.Inspect(self.Id, start);
        self.Refresh();
        Check.True(self.HandleCount - before < 100, $"handles grew by {self.HandleCount - before}");
    }

    [Test] public async Task RestoreRelaunchesAClosedApp()
    {
        var (report, target) = await Clean("window");
        Stop(target);
        var restorer = new SessionRestorer(new JsonStore(Path.Combine(Path.GetTempPath(), "gc-it-" + Guid.NewGuid())),
            new WindowsLauncher(), WindowsContext.Current().WindowsDirectory);
        restorer.Capture(report);
        var earlier = Process.GetProcessesByName("GameClear.TestApp").Select(p => p.Id).ToHashSet();
        Check.Equal(1, restorer.Restore().Launched);
        await Task.Delay(1500);
        var started = Process.GetProcessesByName("GameClear.TestApp").Where(p => !earlier.Contains(p.Id)).ToList();
        Check.Equal(1, started.Count);
        started.ForEach(Stop);
    }
}
