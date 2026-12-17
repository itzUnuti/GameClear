using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameClear.Core;

public sealed class Hotkey
{
    public bool Enabled { get; set; }
    public string Gesture { get; set; } = "";
}

public sealed class AppSettings
{
    public bool LaunchAtStartup { get; set; }
    public bool StartMinimized { get; set; }
    public bool MinimizeToTray { get; set; } = true;
    public bool ConfirmCleanup { get; set; } = true;
    public bool RememberLastProfile { get; set; } = true;
    public int RefreshSeconds { get; set; } = 2;
    public bool SessionRestore { get; set; } = true;
    public bool History { get; set; } = true;
    public int HistoryDays { get; set; } = 30;
    public string Language { get; set; } = "en";
    public string Theme { get; set; } = "dark";
    public Hotkey OpenKey { get; set; } = new() { Enabled = true, Gesture = "Ctrl+Alt+G" };
    public Hotkey CleanKey { get; set; } = new() { Gesture = "Ctrl+Alt+C" };
    public Hotkey RestoreKey { get; set; } = new() { Enabled = true, Gesture = "Ctrl+Alt+R" };
    public Guid LastProfile { get; set; }

    public AppSettings Sanitize()
    {
        RefreshSeconds = Math.Clamp(RefreshSeconds, 1, 30);
        HistoryDays = Math.Clamp(HistoryDays, 1, 365);
        if (Language is not ("en" or "fr" or "es")) Language = "en";
        if (Theme is not ("dark" or "light")) Theme = "dark";
        OpenKey ??= new() { Gesture = "Ctrl+Alt+G" };
        CleanKey ??= new() { Gesture = "Ctrl+Alt+C" };
        RestoreKey ??= new() { Gesture = "Ctrl+Alt+R" };
        return this;
    }
}

public sealed class Profile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Default";
    /// <summary>Application identity to "keep running". Unknown applications are kept.</summary>
    public Dictionary<string, bool> Selections { get; set; } = [];
    public bool Keeps(string appId) => !Selections.TryGetValue(appId, out var keep) || keep;
}

public sealed class InventoryEntry
{
    public string Name { get; set; } = "";
    public string Publisher { get; set; } = "";
    public string Path { get; set; } = "";
}

public sealed class SessionEntry
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public string Signer { get; set; } = "";
    public string Sha256 { get; set; } = "";
}

/// <summary>JSON files in one folder, written atomically. Damaged files are set aside, never fatal.</summary>
public sealed class JsonStore(string directory)
{
    public const long MaxBytes = 4 * 1024 * 1024;
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };
    readonly object sync = new();
    public string Directory { get; } = directory;

    public T Load<T>(string file) where T : class, new()
    {
        lock (sync)
        {
            var path = Path.Combine(Directory, file);
            try
            {
                if (!File.Exists(path)) return new T();
                if (new FileInfo(path).Length > MaxBytes) throw new JsonException("File too large.");
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? new T();
            }
            catch (JsonException)
            {
                try { File.Move(path, path + ".corrupt", true); } catch (IOException) { }
                return new T();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new T(); }
        }
    }

    public bool Save<T>(string file, T value)
    {
        lock (sync)
        {
            try
            {
                System.IO.Directory.CreateDirectory(Directory);
                var path = Path.Combine(Directory, file);
                var temp = path + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(value, Options));
                File.Move(temp, path, true);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }
    }

    public void Delete(string file)
    {
        try { File.Delete(Path.Combine(Directory, file)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

public sealed class ProfileManager
{
    const string FileName = "profiles.json";
    readonly JsonStore store;
    public List<Profile> Profiles { get; }
    public Profile Current { get; private set; }

    public ProfileManager(JsonStore store, Guid lastProfile = default)
    {
        this.store = store;
        Profiles = store.Load<List<Profile>>(FileName).Where(IsValid).ToList();
        if (Profiles.Count == 0) Profiles.Add(new Profile());
        Current = Profiles.FirstOrDefault(p => p.Id == lastProfile) ?? Profiles[0];
    }

    static bool IsValid(Profile? p) => p is { Selections: not null } && !string.IsNullOrWhiteSpace(p.Name);

    public void Save() => store.Save(FileName, Profiles);
    public void Switch(Guid id) => Current = Profiles.FirstOrDefault(p => p.Id == id) ?? Current;

    public void SetKeep(IEnumerable<string> appIds, bool keep)
    {
        foreach (var id in appIds) Current.Selections[id] = keep;
        Save();
    }

    string UniqueName(string wanted, Profile? except = null)
    {
        wanted = string.IsNullOrWhiteSpace(wanted) ? "Profile" : wanted.Trim();
        if (wanted.Length > 60) wanted = wanted[..60];
        var name = wanted;
        for (var i = 2; Profiles.Any(p => p != except && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); i++)
            name = $"{wanted} ({i})";
        return name;
    }

    public Profile Create(string name, Profile? copyOf = null)
    {
        var profile = new Profile { Name = UniqueName(name), Selections = new(copyOf?.Selections ?? []) };
        Profiles.Add(profile);
        Current = profile;
        Save();
        return profile;
    }

    public void Rename(Profile profile, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        profile.Name = UniqueName(name, profile);
        Save();
    }

    public bool Delete(Profile profile)
    {
        if (Profiles.Count <= 1 || !Profiles.Remove(profile)) return false;
        if (Current == profile) Current = Profiles[0];
        Save();
        return true;
    }

    public static string Export(Profile profile) => JsonSerializer.Serialize(profile, JsonStore.Options);

    /// <summary>Imported data only carries selections; it cannot change what is protected.</summary>
    public Profile Import(string json)
    {
        if (json.Length > JsonStore.MaxBytes) throw new JsonException("File too large.");
        var imported = JsonSerializer.Deserialize<Profile>(json, JsonStore.Options);
        if (!IsValid(imported)) throw new JsonException("Not a GameClear profile.");
        return Create(imported!.Name, imported);
    }
}

public sealed class History(JsonStore store)
{
    public const int MaxEntries = 100;
    const string FileName = "history.json";

    public List<CleanupReport> Load(int days) =>
        store.Load<List<CleanupReport>>(FileName)
            .Where(r => r?.Results is not null && r.Time > DateTimeOffset.Now.AddDays(-days))
            .OrderByDescending(r => r.Time).Take(MaxEntries).ToList();

    public void Add(CleanupReport report, int days) =>
        store.Save(FileName, Load(days).Prepend(report).Take(MaxEntries).ToList());

    public void Clear() => store.Delete(FileName);
}

public interface ILauncher
{
    bool Exists(string path);
    string SignerOf(string path, out SignatureState state);
    string Sha256(string path);
    bool Launch(string path);
}

public static class FileHash
{
    public static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}

public sealed record RestoreResult(int Launched, IReadOnlyList<string> Rejected);

public sealed class SessionRestorer(JsonStore store, ILauncher launcher, string windowsDirectory)
{
    const string FileName = "session.json";
    public List<SessionEntry> Pending() => store.Load<List<SessionEntry>>(FileName);

    /// <summary>Records only executable path and verification data, never arguments.</summary>
    public void Capture(CleanupReport report)
    {
        var entries = new List<SessionEntry>();
        foreach (var r in report.Results.Where(r => r.Status == CleanupStatus.Closed && launcher.Exists(r.Path)))
        {
            var signer = launcher.SignerOf(r.Path, out var state);
            if (state == SignatureState.Invalid) continue;
            try
            {
                entries.Add(new SessionEntry
                {
                    Name = r.Name, Path = r.Path,
                    Signer = state == SignatureState.Valid ? signer : "",
                    Sha256 = state == SignatureState.Valid ? "" : launcher.Sha256(r.Path)
                });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        if (entries.Count > 0) store.Save(FileName, entries);
    }

    bool Verify(SessionEntry entry)
    {
        if (entry is null || !entry.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !launcher.Exists(entry.Path))
            return false;
        if (ProtectionEngine.IsUnder(ProtectionEngine.Normalize(entry.Path), ProtectionEngine.Normalize(windowsDirectory)))
            return false;
        try
        {
            var signer = launcher.SignerOf(entry.Path, out var state);
            if (state == SignatureState.Invalid) return false;
            if (entry.Signer.Length > 0) return state == SignatureState.Valid && signer == entry.Signer;
            return entry.Sha256.Length > 0 && launcher.Sha256(entry.Path) == entry.Sha256;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    public RestoreResult Restore()
    {
        var launched = 0;
        var rejected = new List<SessionEntry>();
        foreach (var entry in Pending())
            if (Verify(entry) && launcher.Launch(entry.Path)) launched++;
            else rejected.Add(entry);
        if (rejected.Count == 0) store.Delete(FileName);
        else store.Save(FileName, rejected);
        return new RestoreResult(launched, rejected.Select(e => e.Name).ToList());
    }
}

/// <summary>Small bounded cache, used for icons.</summary>
public sealed class LruCache<TKey, TValue>(int capacity) where TKey : notnull
{
    readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> map = [];
    readonly LinkedList<(TKey Key, TValue Value)> order = new();
    public int Count => map.Count;

    public TValue GetOrAdd(TKey key, Func<TKey, TValue> create)
    {
        if (map.TryGetValue(key, out var node))
        {
            order.Remove(node);
            order.AddFirst(node);
            return node.Value.Value;
        }
        var value = create(key);
        map[key] = order.AddFirst((key, value));
        if (map.Count > capacity)
        {
            map.Remove(order.Last!.Value.Key);
            order.RemoveLast();
        }
        return value;
    }
}
