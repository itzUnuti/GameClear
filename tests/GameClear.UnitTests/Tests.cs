using System.Text.Json;
using GameClear.Core;

static class Fake
{
    public static readonly SystemContext Context = new(999, @"C:\Tools\GameClear.exe", "S-1-5-21-me", 1, @"C:\Windows");
    public static readonly ProtectionEngine Engine = new(Context);

    public static ProcessInfo Process(int pid, string path = @"C:\Apps\Chat\Chat.exe", int parent = 0, long start = 100) => new()
    {
        Pid = pid, ParentPid = parent, StartTime = start, Path = path, Name = path[(path.LastIndexOf('\\') + 1)..],
        OwnerSid = "S-1-5-21-me", SessionId = 1, MemoryBytes = 10
    };

    public static JsonStore Store() => new(Path.Combine(Path.GetTempPath(), "gc-tests-" + Guid.NewGuid().ToString("N")));
    public static Profile Closing(params ProcessInfo[] processes) =>
        new() { Selections = processes.ToDictionary(AppGrouper.IdentityOf, _ => false) };
}

/// <summary>An in-memory machine. No real process is ever touched by these tests.</summary>
sealed class Machine : IProcessSource, IProcessController
{
    public List<ProcessInfo> Processes { get; } = [];
    public HashSet<int> Windows { get; } = [];
    public HashSet<int> IgnoresShutdown { get; } = [];
    public List<int> Asked { get; } = [];
    public bool Deny, WindowsStayOpen;
    public Action<int>? AfterSnapshot;
    int snapshots;

    public IReadOnlyList<ProcessInfo> Snapshot()
    {
        var copy = Processes.ToList();
        AfterSnapshot?.Invoke(++snapshots);
        return copy;
    }
    public long AvailableMemoryBytes() => 1000 - Processes.Sum(p => p.MemoryBytes);
    public CloseRequest CloseWindows(IReadOnlyList<ProcessInfo> processes)
    {
        if (Deny) return CloseRequest.AccessDenied;
        var targets = processes.Where(p => Windows.Contains(p.Pid)).ToList();
        if (targets.Count == 0) return CloseRequest.NoChannel;
        if (!WindowsStayOpen) foreach (var p in targets) { Windows.Remove(p.Pid); Processes.Remove(p); }
        return CloseRequest.Sent;
    }
    public Task<CloseRequest> RequestShutdownAsync(IReadOnlyList<ProcessInfo> processes, CancellationToken token)
    {
        Asked.AddRange(processes.Select(p => p.Pid));
        foreach (var p in processes.Where(p => !IgnoresShutdown.Contains(p.Pid))) Processes.Remove(p);
        return Task.FromResult(CloseRequest.Sent);
    }
    public bool HasVisibleWindows(IReadOnlyList<ProcessInfo> processes) => processes.Any(p => Windows.Contains(p.Pid));
    public bool IsRunning(ProcessInfo p) => Processes.Any(x => x.Pid == p.Pid && x.StartTime == p.StartTime);
    public CloseRequest Terminate(ProcessInfo p)
    {
        Processes.RemoveAll(x => x.Pid == p.Pid && x.StartTime == p.StartTime);
        return CloseRequest.Sent;
    }

    public CleanupService Service() => new(this, this, Fake.Engine)
    {
        Timeout = TimeSpan.FromMilliseconds(60), PollInterval = TimeSpan.FromMilliseconds(5)
    };
}

public class ProtectionTests
{
    static ProtectionReason Of(ProcessInfo p) => Fake.Engine.Classify(p);

    [Test] public void OrdinaryAppIsEligible() => Check.Equal(ProtectionReason.None, Of(Fake.Process(10)));

    [Test] public void UncertaintyProtects()
    {
        var p = Fake.Process(10);
        Check.Equal(ProtectionReason.Unverified, Of(p with { Path = null }));
        Check.Equal(ProtectionReason.Unverified, Of(p with { OwnerSid = null }));
        Check.Equal(ProtectionReason.Unverified, Of(p with { QueryFailed = true }));
        Check.Equal(ProtectionReason.Unverified, Of(p with { StartTime = 0 }));
    }

    [Test] public void SystemSignalsProtect()
    {
        var p = Fake.Process(10);
        Check.Equal(ProtectionReason.Self, Of(p with { Pid = 999 }));
        Check.Equal(ProtectionReason.OtherUser, Of(p with { OwnerSid = "S-1-5-18" }));
        Check.Equal(ProtectionReason.OtherSession, Of(p with { SessionId = 0 }));
        Check.Equal(ProtectionReason.Critical, Of(p with { IsCritical = true }));
        Check.Equal(ProtectionReason.ProtectedProcess, Of(p with { IsProtectedProcess = true }));
        Check.Equal(ProtectionReason.Service, Of(p with { IsService = true }));
        Check.Equal(ProtectionReason.BadSignature, Of(p with { Signature = SignatureState.Invalid }));
        Check.Equal(ProtectionReason.WindowsComponent, Of(Fake.Process(10, @"C:\Windows\explorer.exe")));
    }

    [Test] public void VendorsProtect()
    {
        var p = Fake.Process(10);
        Check.Equal(ProtectionReason.Security, Of(p with { Signer = "Malwarebytes Inc." }));
        Check.Equal(ProtectionReason.Hardware, Of(p with { Publisher = "NVIDIA Corporation" }));
        Check.Equal(ProtectionReason.AudioNetwork, Of(p with { Signer = "Dolby Laboratories, Inc." }));
        Check.Equal(ProtectionReason.AntiCheat, Of(Fake.Process(10, @"C:\Program Files\Riot Vanguard\vgtray.exe")));
        Check.Equal(ProtectionReason.None, Of(p with { Publisher = "Intelligent Widgets Ltd" }));
    }

    [Test] public void SelectionCannotOverrideProtection()
    {
        var machine = new Machine();
        var shell = Fake.Process(10, @"C:\Windows\explorer.exe");
        machine.Processes.Add(shell);
        Check.Equal(0, machine.Service().Eligible(Fake.Closing(shell)).Count);
    }
}

public class GroupingTests
{
    [Test] public void SameExecutableIsOneEntry()
    {
        var processes = Enumerable.Range(10, 12).Select(i => Fake.Process(i)).ToList();
        var app = AppGrouper.Group(processes, Fake.Engine).Single();
        Check.Equal(12, app.Processes.Count);
        Check.Equal(120L, app.MemoryBytes);
    }

    [Test] public void HelpersJoinParentButGamesDoNot()
    {
        var launcher = Fake.Process(10, @"C:\Apps\Steam\steam.exe");
        var helper = Fake.Process(11, @"C:\Apps\Steam\bin\cef\webhelper.exe", 10, 200);
        var game = Fake.Process(12, @"C:\Apps\Steam\steamapps\common\Game\game.exe", 10, 200);
        var apps = AppGrouper.Group([launcher, helper, game], Fake.Engine);
        Check.Equal(2, apps.Count);
    }

    [Test] public void ReusedParentPidIsIgnored()
    {
        var parent = Fake.Process(10, @"C:\Apps\A\a.exe", 0, 500);
        var child = Fake.Process(11, @"C:\Apps\A\sub\b.exe", 10, 100);
        Check.Equal(2, AppGrouper.Group([parent, child], Fake.Engine).Count);
    }

    [Test] public void IdentitySurvivesUpdates()
    {
        string Id(string path) => AppGrouper.IdentityOf(Fake.Process(1, path));
        Check.Equal(Id(@"C:\U\Discord\app-1.0.1\Discord.exe"), Id(@"C:\U\Discord\app-1.0.2\Discord.exe"));
        Check.Equal(Id(@"C:\Program Files\WindowsApps\Spot.App_1.2.0.0_x64__abc123\s.exe"),
            Id(@"C:\Program Files\WindowsApps\Spot.App_1.3.0.0_x64__abc123\s.exe"));
    }

    [Test] public void OneProtectedMemberLocksTheApp()
    {
        var apps = AppGrouper.Group([Fake.Process(10), Fake.Process(11) with { IsService = true }], Fake.Engine);
        Check.Equal(ProtectionReason.Service, apps.Single().Protection);
    }
}

public class CleanupTests
{
    static (Machine, ProcessInfo) One(bool window = false)
    {
        var machine = new Machine();
        var p = Fake.Process(10);
        machine.Processes.Add(p);
        if (window) machine.Windows.Add(10);
        return (machine, p);
    }

    [Test] public async Task NewApplicationsAreKept()
    {
        var (machine, _) = One();
        var report = await machine.Service().CleanAsync(new Profile());
        Check.Equal(0, report!.Results.Count);
        Check.Equal(1, machine.Processes.Count);
    }

    [Test] public async Task ClosesUncheckedAndMeasuresMemory()
    {
        var (machine, p) = One(window: true);
        var report = await machine.Service().CleanAsync(Fake.Closing(p));
        Check.Equal(1, report!.Count(CleanupStatus.Closed));
        Check.Equal(10L, report.AvailableChange);
    }

    [Test] public async Task OpenWindowIsNeverEscalated()
    {
        var (machine, p) = One(window: true);
        machine.WindowsStayOpen = true;
        var report = await machine.Service().CleanAsync(Fake.Closing(p));
        Check.Equal(1, report!.Count(CleanupStatus.NeedsAttention));
        Check.Equal(0, machine.Asked.Count);
        Check.Equal(1, machine.Processes.Count);
    }

    [Test] public async Task UnresponsiveAppIsNotForced()
    {
        var (machine, p) = One();
        machine.IgnoresShutdown.Add(10);
        var report = await machine.Service().CleanAsync(Fake.Closing(p));
        Check.Equal(1, report!.Count(CleanupStatus.Failed));
        Check.Equal(1, machine.Processes.Count);
        Check.True(await machine.Service().ForceCloseAsync(AppGrouper.IdentityOf(p)));
        Check.Equal(0, machine.Processes.Count);
    }

    [Test] public async Task AccessDeniedIsReported()
    {
        var (machine, p) = One();
        machine.Deny = true;
        var report = await machine.Service().CleanAsync(Fake.Closing(p));
        Check.Equal(CleanupDetail.AccessDenied, report!.Results.Single().Detail);
    }

    [Test] public async Task ExitDuringCleanupIsSkipped()
    {
        var (machine, p) = One();
        machine.AfterSnapshot = n => { if (n == 1) machine.Processes.Clear(); };
        var report = await machine.Service().CleanAsync(Fake.Closing(p));
        Check.Equal(CleanupDetail.AlreadyExited, report!.Results.Single().Detail);
    }

    [Test] public async Task ReusedPidIsNotTargeted()
    {
        var (machine, p) = One();
        var other = Fake.Process(10, @"C:\Apps\Other\Other.exe", 0, 900);
        machine.AfterSnapshot = n => { if (n == 1) { machine.Processes.Clear(); machine.Processes.Add(other); } };
        await machine.Service().CleanAsync(Fake.Closing(p));
        Check.Equal(0, machine.Asked.Count);
        Check.Equal(1, machine.Processes.Count);
    }

    [Test] public async Task BecomingProtectedSkips()
    {
        var (machine, p) = One();
        machine.AfterSnapshot = n => { if (n == 1) machine.Processes[0] = p with { IsCritical = true }; };
        var report = await machine.Service().CleanAsync(Fake.Closing(p));
        Check.Equal(CleanupDetail.NowProtected, report!.Results.Single().Detail);
        Check.Equal(0, machine.Asked.Count);
    }

    [Test] public async Task OnlyConfirmedApplicationsAreClosed()
    {
        var (machine, p) = One();
        var report = await machine.Service().CleanAsync(Fake.Closing(p), []);
        Check.Equal(0, report!.Results.Count);
    }

    [Test] public async Task ConcurrentCleanupIsRefused()
    {
        var (machine, p) = One();
        machine.IgnoresShutdown.Add(10);
        var service = machine.Service();
        var first = service.CleanAsync(Fake.Closing(p));
        Check.True(await service.CleanAsync(Fake.Closing(p)) is null);
        Check.True(await first is not null);
    }
}

public class StorageTests
{
    [Test] public void SelectionsSurviveRestartAndProfilesAreIndependent()
    {
        var store = Fake.Store();
        var manager = new ProfileManager(store);
        var first = manager.Current;
        manager.SetKeep(["a"], false);
        var second = manager.Create("Valorant", first);
        manager.SetKeep(["a"], true);
        var reloaded = new ProfileManager(store, second.Id);
        Check.True(reloaded.Current.Keeps("a"));
        reloaded.Switch(first.Id);
        Check.True(!reloaded.Current.Keeps("a"));
    }

    [Test] public void ProfileOperations()
    {
        var manager = new ProfileManager(Fake.Store());
        Check.True(!manager.Delete(manager.Current));
        var copy = manager.Create("Default");
        Check.Equal("Default (2)", copy.Name);
        manager.Rename(copy, "Streaming");
        var imported = manager.Import(ProfileManager.Export(copy));
        Check.Equal("Streaming (2)", imported.Name);
        Check.True(imported.Id != copy.Id);
        Check.True(manager.Delete(imported));
        Check.Throws<JsonException>(() => manager.Import("{ nope"));
        Check.Throws<JsonException>(() => manager.Import("""{"Name":"","Selections":null}"""));
    }

    [Test] public void InvalidJsonFallsBackToDefaults()
    {
        var store = Fake.Store();
        Directory.CreateDirectory(store.Directory);
        var file = Path.Combine(store.Directory, "settings.json");
        File.WriteAllText(file, "{ broken");
        Check.True(store.Load<AppSettings>("settings.json").MinimizeToTray);
        Check.True(File.Exists(file + ".corrupt"));
        Check.True(!store.Load<AppSettings>("settings.json").CleanKey.Enabled);
    }

    [Test] public void HistoryIsBounded()
    {
        var history = new History(Fake.Store());
        for (var i = 0; i < History.MaxEntries + 5; i++)
            history.Add(new CleanupReport(DateTimeOffset.Now, "p", [], 1, 2, TimeSpan.Zero), 30);
        Check.Equal(History.MaxEntries, history.Load(30).Count);
    }

    [Test] public void IconCacheIsBounded()
    {
        var cache = new LruCache<int, int>(3);
        for (var i = 0; i < 10; i++) cache.GetOrAdd(i, k => k);
        Check.Equal(3, cache.Count);
    }

    [Test] public void LanguagesAreComplete()
    {
        Check.Equal(Strings.English.Count, Strings.French.Count);
        Check.Equal(Strings.English.Count, Strings.Spanish.Count);
        foreach (var (key, text) in Strings.English)
            foreach (var other in new[] { Strings.French[key], Strings.Spanish[key] })
                Check.Equal(text.Contains("{0}"), other.Contains("{0}"));
        Check.Equal("Limpiar", Strings.Get("es", "Clean"));
        foreach (var name in Enum.GetNames<ProtectionReason>().Concat(Enum.GetNames<CleanupDetail>()))
            Check.True(Strings.English.ContainsKey(name), name);
    }
}

public class RestoreTests : ILauncher
{
    string signer = "Acme";
    readonly List<string> launched = [];
    public bool Exists(string path) => true;
    public string SignerOf(string path, out SignatureState state) { state = SignatureState.Valid; return signer; }
    public string Sha256(string path) => "x";
    public bool Launch(string path) { launched.Add(path); return true; }

    static CleanupReport Report(params CleanupStatus[] statuses) => new(DateTimeOffset.Now, "p",
        statuses.Select((s, i) => new CleanupResult($"{i}", $"app{i}", $@"C:\Apps\{i}.exe", "Acme", s, CleanupDetail.Exited)).ToList(),
        0, 0, TimeSpan.Zero);

    [Test] public void RestoresOnlyWhatWasClosed()
    {
        var restorer = new SessionRestorer(Fake.Store(), this, @"C:\Windows");
        restorer.Capture(Report(CleanupStatus.Closed, CleanupStatus.Failed));
        Check.Equal(1, restorer.Restore().Launched);
        Check.Equal(0, restorer.Pending().Count);
    }

    [Test] public void ChangedPublisherIsRejected()
    {
        var restorer = new SessionRestorer(Fake.Store(), this, @"C:\Windows");
        restorer.Capture(Report(CleanupStatus.Closed));
        signer = "Somebody else";
        Check.Equal(1, restorer.Restore().Rejected.Count);
        Check.Equal(0, launched.Count);
    }
}
