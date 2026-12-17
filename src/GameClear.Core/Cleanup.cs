using System.Diagnostics;

namespace GameClear.Core;

public interface IProcessSource
{
    /// <summary>All processes right now, with security facts freshly verified for new instances.</summary>
    IReadOnlyList<ProcessInfo> Snapshot();
    long AvailableMemoryBytes();
}

public enum CloseRequest { Sent, NoChannel, AccessDenied, Gone, Blocked }

public interface IProcessController
{
    /// <summary>Posts a normal close to the visible windows of these processes. Returns NoChannel if there are none.</summary>
    CloseRequest CloseWindows(IReadOnlyList<ProcessInfo> processes);
    /// <summary>Asks windowless or tray processes to exit, without ever forcing them.</summary>
    Task<CloseRequest> RequestShutdownAsync(IReadOnlyList<ProcessInfo> processes, CancellationToken token);
    bool HasVisibleWindows(IReadOnlyList<ProcessInfo> processes);
    bool IsRunning(ProcessInfo process);
    /// <summary>Terminates exactly this instance (Pid and StartTime must both match).</summary>
    CloseRequest Terminate(ProcessInfo process);
}

public enum CleanupStatus { Closed, Skipped, Failed, NeedsAttention }
public enum CleanupDetail { Exited, AlreadyExited, NowProtected, AccessDenied, StillRunning, WindowOpen, Refused, Restarted, Cancelled, Error }

public sealed record CleanupResult(string Id, string Name, string Path, string Signer, CleanupStatus Status, CleanupDetail Detail);

public sealed record CleanupReport(
    DateTimeOffset Time, string Profile, IReadOnlyList<CleanupResult> Results,
    long AvailableBefore, long AvailableAfter, TimeSpan Duration)
{
    public int Count(CleanupStatus status) => Results.Count(r => r.Status == status);
    public long AvailableChange => AvailableAfter - AvailableBefore;
}

public sealed class CleanupService(IProcessSource source, IProcessController controller, ProtectionEngine engine)
{
    readonly SemaphoreSlim gate = new(1, 1);
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMilliseconds(200);

    public IReadOnlyList<AppGroup> Eligible(Profile profile) =>
        AppGrouper.Group(source.Snapshot(), engine).Where(a => !a.IsProtected && !profile.Keeps(a.Id)).ToList();

    /// <summary>Returns null when another cleanup is already running.</summary>
    /// <param name="approved">If given, only these applications (the ones the user confirmed) may be closed.</param>
    public async Task<CleanupReport?> CleanAsync(Profile profile, IReadOnlyCollection<string>? approved = null, CancellationToken token = default)
    {
        if (!await gate.WaitAsync(0, CancellationToken.None)) return null;
        try
        {
            var clock = Stopwatch.StartNew();
            var before = source.AvailableMemoryBytes();
            var targets = Eligible(profile).Where(a => approved is null || approved.Contains(a.Id)).ToList();
            var results = (await Task.WhenAll(targets.Select(a => CloseAsync(a, token)))).ToList();

            // An application that relaunched itself was not really closed.
            var running = AppGrouper.Group(source.Snapshot(), engine).Select(a => a.Id).ToHashSet();
            for (var i = 0; i < results.Count; i++)
                if (results[i].Status == CleanupStatus.Closed && running.Contains(results[i].Id))
                    results[i] = results[i] with { Status = CleanupStatus.Failed, Detail = CleanupDetail.Restarted };

            return new CleanupReport(DateTimeOffset.Now, profile.Name, results, before, source.AvailableMemoryBytes(), clock.Elapsed);
        }
        finally { gate.Release(); }
    }

    async Task<CleanupResult> CloseAsync(AppGroup app, CancellationToken token)
    {
        CleanupResult Result(CleanupStatus s, CleanupDetail d) =>
            new(app.Id, app.Name, app.Path, app.Processes[0].Signer, s, d);
        try
        {
            token.ThrowIfCancellationRequested();
            var live = Revalidate(app, out var blocked);
            if (blocked) return Result(CleanupStatus.Skipped, CleanupDetail.NowProtected);
            if (live.Count == 0) return Result(CleanupStatus.Skipped, CleanupDetail.AlreadyExited);

            var clock = Stopwatch.StartNew();
            var sent = controller.CloseWindows(live);
            if (sent == CloseRequest.AccessDenied) return Result(CleanupStatus.Failed, CleanupDetail.AccessDenied);
            // Give windows a moment to close or to raise a "save changes?" prompt.
            if (sent == CloseRequest.Sent) await WaitForExit(live, TimeSpan.FromTicks(Timeout.Ticks / 3), token);

            live = live.Where(controller.IsRunning).ToList();
            if (live.Count == 0) return Result(CleanupStatus.Closed, CleanupDetail.Exited);
            // A window that is still open may hold unsaved work: stop here and never escalate.
            if (controller.HasVisibleWindows(live)) return Result(CleanupStatus.NeedsAttention, CleanupDetail.WindowOpen);

            var asked = await controller.RequestShutdownAsync(live, token);
            var left = Timeout - clock.Elapsed;
            if (await WaitForExit(live, left > PollInterval ? left : PollInterval, token))
                return Result(CleanupStatus.Closed, CleanupDetail.Exited);
            if (controller.HasVisibleWindows(live)) return Result(CleanupStatus.NeedsAttention, CleanupDetail.WindowOpen);
            return asked switch
            {
                CloseRequest.AccessDenied => Result(CleanupStatus.Failed, CleanupDetail.AccessDenied),
                CloseRequest.Blocked or CloseRequest.NoChannel => Result(CleanupStatus.Skipped, CleanupDetail.Refused),
                _ => Result(CleanupStatus.Failed, CleanupDetail.StillRunning)
            };
        }
        catch (OperationCanceledException) { return Result(CleanupStatus.Skipped, CleanupDetail.Cancelled); }
        catch (UnauthorizedAccessException) { return Result(CleanupStatus.Failed, CleanupDetail.AccessDenied); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            return Result(CleanupStatus.Failed, CleanupDetail.Error);
        }
    }

    /// <summary>
    /// Re-reads each instance. A reused PID has another StartTime and is ignored. If any process now
    /// belonging to this application is protected, the whole application is left alone.
    /// </summary>
    List<ProcessInfo> Revalidate(AppGroup app, out bool blocked)
    {
        var current = AppGrouper.Group(source.Snapshot(), engine);
        var keys = app.Processes.Select(p => (p.Pid, p.StartTime)).ToHashSet();
        var matches = current.Where(a => a.Id == app.Id || a.Processes.Any(p => keys.Contains((p.Pid, p.StartTime)))).ToList();
        blocked = matches.Any(a => a.IsProtected || a.Id != app.Id);
        return blocked ? [] : matches.SelectMany(a => a.Processes).ToList();
    }

    async Task<bool> WaitForExit(IReadOnlyList<ProcessInfo> processes, TimeSpan timeout, CancellationToken token)
    {
        var clock = Stopwatch.StartNew();
        while (processes.Any(controller.IsRunning))
        {
            if (clock.Elapsed >= timeout) return false;
            await Task.Delay(PollInterval, token);
        }
        return true;
    }

    /// <summary>Manual action only. The caller must have shown a data-loss warning.</summary>
    public async Task<bool> ForceCloseAsync(string appId, CancellationToken token = default)
    {
        if (!await gate.WaitAsync(0, CancellationToken.None)) return false;
        try
        {
            var app = AppGrouper.Group(source.Snapshot(), engine).FirstOrDefault(a => a.Id == appId);
            if (app is null || app.IsProtected) return false;
            foreach (var process in app.Processes) controller.Terminate(process);
            return await WaitForExit(app.Processes, TimeSpan.FromSeconds(3), token);
        }
        finally { gate.Release(); }
    }
}
