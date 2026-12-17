using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Data;
using System.Windows.Threading;
using GameClear.Core;
using GameClear.Infrastructure;
using GameClear.Native;
using Microsoft.Win32;

namespace GameClear.Desktop;

/// <summary>A dropdown entry. Its label changes in place, so the selection survives a language switch.</summary>
public sealed class Choice(string key, string? fixedLabel = null) : Observable
{
    public string Key { get; } = key;
    public string Label => fixedLabel ?? Loc.T(Key);
}
public sealed record HistoryItem(DateTimeOffset Time, string Profile, string Details);

public sealed class MainViewModel : Observable
{
    const string SettingsFile = "settings.json", InventoryFile = "inventory.json";
    readonly JsonStore store;
    readonly WindowsProcessSource source = new();
    readonly ProtectionEngine engine;
    readonly CleanupService cleanup;
    readonly History history;
    readonly SessionRestorer restorer;
    readonly Dictionary<string, InventoryEntry> inventory;
    readonly Dictionary<string, AppRow> byId = [];
    readonly DispatcherTimer timer = new(DispatcherPriority.Background);
    readonly CancellationTokenSource shutdown = new();
    Dictionary<(int, long), TimeSpan> cpuTimes = [];
    long sampleStamp;
    (long Idle, long Total) systemCpu;
    bool refreshing, busy, visible, paused;

    public AppSettings Settings { get; private set; }
    public ProfileManager Profiles { get; }
    public ObservableCollection<Profile> ProfileList { get; } = [];
    public ObservableCollection<AppRow> Rows { get; } = [];
    public ListCollectionView Apps { get; }
    public ObservableCollection<HistoryItem> Reports { get; } = [];
    public IDialogs Dialogs { get; set; } = null!;
    /// <summary>Raised after settings change so that theme, tray and shortcuts can follow.</summary>
    public event Action? SettingsChanged;

    public Command CleanCommand { get; }
    public Command RestoreCommand { get; }
    public Command SelectAllCommand { get; }
    public Command DeselectAllCommand { get; }
    public Command ForceCloseCommand { get; }
    public Command NavigateCommand { get; }
    public Command DetailsCommand { get; }
    public Command NewProfileCommand { get; }
    public Command DuplicateProfileCommand { get; }
    public Command RenameProfileCommand { get; }
    public Command DeleteProfileCommand { get; }
    public Command ImportProfileCommand { get; }
    public Command ExportProfileCommand { get; }
    public Command ClearHistoryCommand { get; }
    public Command ResetCommand { get; }

    public MainViewModel()
    {
        store = new JsonStore(AppPaths.Data);
        Settings = store.Load<AppSettings>(SettingsFile).Sanitize();
        Loc.Instance.Use(Settings.Language);
        var context = WindowsContext.Current();
        engine = new ProtectionEngine(context);
        cleanup = new CleanupService(source, new WindowsProcessController(), engine);
        history = new History(store);
        restorer = new SessionRestorer(store, new WindowsLauncher(), context.WindowsDirectory);
        inventory = store.Load<Dictionary<string, InventoryEntry>>(InventoryFile);
        Profiles = new ProfileManager(store, Settings.RememberLastProfile ? Settings.LastProfile : default);

        Apps = new ListCollectionView(Rows) { Filter = Matches, IsLiveFiltering = true, IsLiveSorting = true };
        foreach (var p in new[] { nameof(AppRow.Name), nameof(AppRow.IsProtected), nameof(AppRow.Marked) })
            Apps.LiveFilteringProperties.Add(p);
        ApplySort();

        CleanCommand = new Command(_ => _ = CleanAsync(), _ => !busy);
        RestoreCommand = new Command(_ => _ = RestoreAsync(), _ => !busy);
        SelectAllCommand = new Command(() => SetAll(true));
        DeselectAllCommand = new Command(() => SetAll(false));
        ForceCloseCommand = new Command(_ => _ = ForceCloseAsync(), _ => !busy && SelectedApp is { IsProtected: false });
        NavigateCommand = new Command(p => Page = (string)p!);
        DetailsCommand = new Command(p => { SelectedApp = (AppRow)p!; Page = "Applications"; });
        NewProfileCommand = new Command(() => WithName("New", "", n => Profiles.Create(n)));
        DuplicateProfileCommand = new Command(() => WithName("Duplicate", CurrentProfile.Name, n => Profiles.Create(n, CurrentProfile)));
        RenameProfileCommand = new Command(() => WithName("Rename", CurrentProfile.Name, n => Profiles.Rename(CurrentProfile, n)));
        DeleteProfileCommand = new Command(_ => DeleteProfile(), _ => Profiles.Profiles.Count > 1);
        ImportProfileCommand = new Command(Import);
        ExportProfileCommand = new Command(Export);
        ClearHistoryCommand = new Command(() => { history.Clear(); LoadHistory(); });
        ResetCommand = new Command(Reset);

        timer.Tick += async (_, _) => await RefreshAsync();
        SyncProfiles();
        LoadHistory();
    }

    // ----- navigation, list, filters -----
    string page = "Dashboard", search = "", sort = "SortRam";
    bool showProtected, onlyCleanup;
    AppRow? selected;

    public string Page { get => page; set => Set(ref page, value); }
    public AppRow? SelectedApp { get => selected; set => Set(ref selected, value); }
    public string Search { get => search; set { if (Set(ref search, value)) Apps.Refresh(); } }
    public bool ShowProtected { get => showProtected; set { if (Set(ref showProtected, value)) Apps.Refresh(); } }
    public bool OnlyCleanup { get => onlyCleanup; set { if (Set(ref onlyCleanup, value)) Apps.Refresh(); } }
    public string Sort { get => sort; set { if (value is not null && Set(ref sort, value)) ApplySort(); } }
    public IReadOnlyList<Choice> SortChoices { get; } = [new("SortRam"), new("SortCpu"), new("SortName")];

    bool Matches(object item)
    {
        var row = (AppRow)item;
        return (ShowProtected || !row.IsProtected) && (!OnlyCleanup || row.Marked) &&
               (Search.Length == 0 || row.Name.Contains(Search, StringComparison.CurrentCultureIgnoreCase) ||
                row.Publisher.Contains(Search, StringComparison.CurrentCultureIgnoreCase));
    }

    void ApplySort()
    {
        var (property, direction) = Sort switch
        {
            "SortCpu" => (nameof(AppRow.Cpu), ListSortDirection.Descending),
            "SortName" => (nameof(AppRow.Name), ListSortDirection.Ascending),
            _ => (nameof(AppRow.MemoryBytes), ListSortDirection.Descending)
        };
        Apps.SortDescriptions.Clear();
        Apps.SortDescriptions.Add(new SortDescription(property, direction));
        Apps.LiveSortingProperties.Clear();
        Apps.LiveSortingProperties.Add(property);
    }

    void SetAll(bool keep)
    {
        var rows = Rows.Where(r => !r.IsProtected).ToList();
        Profiles.SetKeep(rows.Select(r => r.Id), keep);
        _ = RefreshAsync();
    }

    void KeepChanged(AppRow row, bool keep)
    {
        Profiles.SetKeep([row.Id], keep);
        UpdateTargets();
    }

    // ----- monitoring -----
    public string RamText { get; private set; } = "-";
    public string RamDetail { get; private set; } = "";
    public double RamPercent { get; private set; }
    public string CpuText { get; private set; } = "-";
    public double CpuPercent { get; private set; }
    public int TargetCount { get; private set; }
    public string TargetFootprint { get; private set; } = "0 MB";

    public bool Paused
    {
        get => paused;
        set { if (Set(ref paused, value)) Schedule(); }
    }

    public void SetVisible(bool value)
    {
        visible = value;
        Schedule();
        if (value) _ = RefreshAsync();
    }

    void Schedule()
    {
        timer.Stop();
        if (paused || shutdown.IsCancellationRequested) return;
        timer.Interval = TimeSpan.FromSeconds(visible ? Settings.RefreshSeconds : 120);
        timer.Start();
    }

    public async Task RefreshAsync()
    {
        if (refreshing || shutdown.IsCancellationRequested) return;
        refreshing = true;
        try
        {
            var groups = await Task.Run(() => AppGrouper.Group(source.Snapshot(), engine), shutdown.Token);
            Apply(groups);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { Debug.WriteLine(e); }
        finally { refreshing = false; }
    }

    void Apply(IReadOnlyList<AppGroup> groups)
    {
        var now = Stopwatch.GetTimestamp();
        var elapsed = sampleStamp == 0 ? 0 : Stopwatch.GetElapsedTime(sampleStamp, now).TotalMilliseconds * Environment.ProcessorCount;
        var next = new Dictionary<(int, long), TimeSpan>();
        var seen = new HashSet<string>();
        var inventoryChanged = false;

        foreach (var app in groups)
        {
            var used = 0.0;
            foreach (var p in app.Processes)
            {
                next[(p.Pid, p.StartTime)] = p.CpuTime;
                if (elapsed > 0 && cpuTimes.TryGetValue((p.Pid, p.StartTime), out var before))
                    used += (p.CpuTime - before).TotalMilliseconds / elapsed * 100;
            }
            // Processes whose identity cannot be read are protected and only clutter the inventory.
            if (app.Id.StartsWith("unverified:", StringComparison.Ordinal) && app.Processes[0].Pid <= 4) continue;
            seen.Add(app.Id);
            if (!byId.TryGetValue(app.Id, out var row))
            {
                row = new AppRow(app.Id, KeepChanged);
                row.Update(app, used, Profiles.Current.Keeps(app.Id));
                byId[app.Id] = row;
                Rows.Add(row);
            }
            else row.Update(app, used, Profiles.Current.Keeps(app.Id));

            if (!app.IsProtected && !inventory.ContainsKey(app.Id) && inventory.Count < 2000)
            {
                inventory[app.Id] = new InventoryEntry { Name = app.Name, Publisher = app.Publisher, Path = app.Path };
                inventoryChanged = true;
            }
        }

        foreach (var id in byId.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            Rows.Remove(byId[id]);
            byId.Remove(id);
        }
        cpuTimes = next;
        sampleStamp = now;
        if (inventoryChanged) store.Save(InventoryFile, inventory);
        UpdateSystem();
        UpdateTargets();
    }

    void UpdateSystem()
    {
        var (total, available) = SystemApi.Memory();
        RamText = Format.Bytes(total - available);
        RamDetail = $"/ {Format.Bytes(total)}";
        RamPercent = 100.0 * (total - available) / total;
        var cpu = SystemApi.CpuTimes();
        if (systemCpu.Total > 0 && cpu.Total > systemCpu.Total)
        {
            CpuPercent = Math.Clamp(100.0 * (1 - (double)(cpu.Idle - systemCpu.Idle) / (cpu.Total - systemCpu.Total)), 0, 100);
            CpuText = $"{CpuPercent:0} %";
        }
        systemCpu = cpu;
        foreach (var n in new[] { nameof(RamText), nameof(RamDetail), nameof(RamPercent), nameof(CpuText), nameof(CpuPercent) }) Raise(n);
    }

    void UpdateTargets()
    {
        var targets = Rows.Where(r => r.Marked).ToList();
        TargetCount = targets.Count;
        TargetFootprint = Format.Bytes(targets.Sum(r => r.MemoryBytes));
        Raise(nameof(TargetCount));
        Raise(nameof(TargetFootprint));
    }

    // ----- cleanup and restore -----
    public bool Busy
    {
        get => busy;
        private set { if (Set(ref busy, value)) System.Windows.Input.CommandManager.InvalidateRequerySuggested(); }
    }

    public async Task CleanAsync()
    {
        if (Busy) return;
        Busy = true;
        try
        {
            var profile = Profiles.Current;
            var targets = await Task.Run(() => cleanup.Eligible(profile));
            if (targets.Count == 0) { Dialogs.Info(Loc.T("Clean"), Loc.T("NothingToClose")); return; }
            if (Settings.ConfirmCleanup &&
                !Dialogs.Confirm(Loc.T("ConfirmTitle"), Loc.T("ConfirmText") + "\n\n" + string.Join('\n', targets.Select(t => "  " + t.Name))))
                return;
            var approved = targets.Select(t => t.Id).ToHashSet();
            var report = await Task.Run(() => cleanup.CleanAsync(profile, approved, shutdown.Token));
            if (report is null) return;
            if (Settings.SessionRestore) await Task.Run(() => restorer.Capture(report));
            if (Settings.History) history.Add(report, Settings.HistoryDays);
            LoadHistory();
            await RefreshAsync();
            Dialogs.Report(Loc.T("Report"), Describe(report));
        }
        finally { Busy = false; }
    }

    public static string Describe(CleanupReport report)
    {
        var lines = new List<string>();
        foreach (var status in Enum.GetValues<CleanupStatus>())
        {
            var matching = report.Results.Where(r => r.Status == status).ToList();
            lines.Add($"{Loc.T(status.ToString())}: {matching.Count}");
            lines.AddRange(matching.Select(r => $"      {r.Name} - {Loc.T(r.Detail.ToString())}"));
        }
        lines.Add("");
        lines.Add($"{Loc.T("Before")}: {Format.Bytes(report.AvailableBefore)}");
        lines.Add($"{Loc.T("After")}: {Format.Bytes(report.AvailableAfter)}");
        lines.Add($"{Loc.T("Change")}: {(report.AvailableChange > 0 ? "+" : "")}{Format.Bytes(report.AvailableChange)}");
        lines.Add($"{Loc.T("Duration")}: {report.Duration.TotalSeconds:0.0} s");
        return string.Join('\n', lines);
    }

    public async Task RestoreAsync()
    {
        if (Busy) return;
        if (!Settings.SessionRestore || restorer.Pending().Count == 0)
        {
            Dialogs.Info(Loc.T("Restore"), Loc.T("NothingToRestore"));
            return;
        }
        var names = string.Join('\n', restorer.Pending().Select(e => "  " + e.Name));
        if (!Dialogs.Confirm(Loc.T("Restore"), Loc.T("RestoreNote") + "\n\n" + names)) return;
        Busy = true;
        try
        {
            var result = await Task.Run(restorer.Restore);
            var text = string.Format(Loc.T("Restored"), result.Launched);
            if (result.Rejected.Count > 0) text += "\n" + string.Format(Loc.T("NotRestored"), string.Join(", ", result.Rejected));
            Dialogs.Info(Loc.T("Restore"), text);
        }
        finally { Busy = false; }
    }

    async Task ForceCloseAsync()
    {
        var app = SelectedApp;
        if (app is null || app.IsProtected || Busy) return;
        if (!Dialogs.Confirm(Loc.T("ForceClose"), string.Format(Loc.T("ForceWarning"), app.Name))) return;
        Busy = true;
        try
        {
            if (!await cleanup.ForceCloseAsync(app.Id, shutdown.Token)) Dialogs.Info(Loc.T("ForceClose"), Loc.T("ForceFailed"));
            await RefreshAsync();
        }
        finally { Busy = false; }
    }

    // ----- profiles -----
    public Profile CurrentProfile
    {
        get => Profiles.Current;
        set
        {
            if (value is null || value == Profiles.Current) return;
            Profiles.Switch(value.Id);
            ProfileChanged();
        }
    }

    void ProfileChanged()
    {
        Settings.LastProfile = Profiles.Current.Id;
        store.Save(SettingsFile, Settings);
        Raise(nameof(CurrentProfile));
        _ = RefreshAsync();
        SettingsChanged?.Invoke();
    }

    void SyncProfiles()
    {
        // Rebuilt so that renamed entries are redrawn.
        ProfileList.Clear();
        foreach (var p in Profiles.Profiles) ProfileList.Add(p);
        Raise(nameof(CurrentProfile));
    }

    void WithName(string title, string initial, Action<string> action)
    {
        var name = Dialogs.Prompt(Loc.T(title), Loc.T("ProfileName"), initial);
        if (string.IsNullOrWhiteSpace(name)) return;
        action(name);
        SyncProfiles();
        ProfileChanged();
    }

    void DeleteProfile()
    {
        if (!Dialogs.Confirm(Loc.T("Delete"), string.Format(Loc.T("DeleteProfile"), CurrentProfile.Name))) return;
        Profiles.Delete(CurrentProfile);
        SyncProfiles();
        ProfileChanged();
    }

    void Import()
    {
        var dialog = new OpenFileDialog { Filter = "JSON (*.json)|*.json" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            if (new FileInfo(dialog.FileName).Length > JsonStore.MaxBytes) throw new JsonException();
            Profiles.Import(File.ReadAllText(dialog.FileName));
            SyncProfiles();
            ProfileChanged();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            Dialogs.Info(Loc.T("Import"), Loc.T("ImportFailed"));
        }
    }

    void Export()
    {
        var dialog = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "profile.json" };
        if (dialog.ShowDialog() != true) return;
        try { File.WriteAllText(dialog.FileName, ProfileManager.Export(CurrentProfile)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Dialogs.Info(Loc.T("Export"), e.Message); }
    }

    void LoadHistory()
    {
        Reports.Clear();
        foreach (var r in history.Load(Settings.HistoryDays)) Reports.Add(new HistoryItem(r.Time, r.Profile, Describe(r)));
        Raise(nameof(HistoryEmpty));
    }

    public bool HistoryEmpty => Reports.Count == 0;

    // ----- settings -----
    void Change(Action<AppSettings> change)
    {
        change(Settings);
        Settings.Sanitize();
        store.Save(SettingsFile, Settings);
        Schedule();
        SettingsChanged?.Invoke();
    }

    public bool LaunchAtStartup { get => Settings.LaunchAtStartup; set { if (StartupRegistration.Set(value)) Change(s => s.LaunchAtStartup = value); Raise(); } }
    public bool StartMinimized { get => Settings.StartMinimized; set => Change(s => s.StartMinimized = value); }
    public bool MinimizeToTray { get => Settings.MinimizeToTray; set => Change(s => s.MinimizeToTray = value); }
    public bool ConfirmCleanup { get => Settings.ConfirmCleanup; set => Change(s => s.ConfirmCleanup = value); }
    public bool RememberLastProfile { get => Settings.RememberLastProfile; set => Change(s => s.RememberLastProfile = value); }
    public int RefreshSeconds { get => Settings.RefreshSeconds; set { Change(s => s.RefreshSeconds = value); Raise(); } }
    public bool SessionRestore { get => Settings.SessionRestore; set { Change(s => s.SessionRestore = value); if (!value) store.Delete("session.json"); } }
    public bool HistoryEnabled { get => Settings.History; set => Change(s => s.History = value); }
    public int HistoryDays { get => Settings.HistoryDays; set { Change(s => s.HistoryDays = value); Raise(); LoadHistory(); } }
    public bool OpenKeyEnabled { get => Settings.OpenKey.Enabled; set => Change(s => s.OpenKey.Enabled = value); }
    public bool CleanKeyEnabled { get => Settings.CleanKey.Enabled; set => Change(s => s.CleanKey.Enabled = value); }
    public bool RestoreKeyEnabled { get => Settings.RestoreKey.Enabled; set => Change(s => s.RestoreKey.Enabled = value); }
    public string OpenKeyGesture { get => Settings.OpenKey.Gesture; set => Change(s => s.OpenKey.Gesture = value.Trim()); }
    public string CleanKeyGesture { get => Settings.CleanKey.Gesture; set => Change(s => s.CleanKey.Gesture = value.Trim()); }
    public string RestoreKeyGesture { get => Settings.RestoreKey.Gesture; set => Change(s => s.RestoreKey.Gesture = value.Trim()); }

    public IReadOnlyList<Choice> Languages { get; } = [new("en", "English"), new("fr", "Français"), new("es", "Español")];
    public IReadOnlyList<Choice> Themes { get; } = [new("dark"), new("light")];

    public string Language
    {
        get => Settings.Language;
        set
        {
            if (value is null || value == Settings.Language) return;
            Loc.Instance.Use(value);
            Change(s => s.Language = value);
            Relocalize();
            Raise();
        }
    }

    public string Theme
    {
        get => Settings.Theme;
        set { if (value is not null && value != Settings.Theme) Change(s => s.Theme = value); }
    }

    void Relocalize()
    {
        foreach (var row in Rows) row.Relocalize();
        LoadHistory();
        foreach (var choice in SortChoices.Concat(Themes)) choice.Raise(nameof(Choice.Label));
    }

    void Reset()
    {
        if (!Dialogs.Confirm(Loc.T("Reset"), Loc.T("Reset") + "?")) return;
        StartupRegistration.Set(false);
        Settings = new AppSettings { LastProfile = Profiles.Current.Id };
        Loc.Instance.Use(Settings.Language);
        Change(_ => { });
        Relocalize();
        Raise(string.Empty);
    }

    public void Shutdown()
    {
        timer.Stop();
        shutdown.Cancel();
    }
}
