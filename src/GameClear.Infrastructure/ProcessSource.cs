using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using GameClear.Core;
using GameClear.Native;

namespace GameClear.Infrastructure;

public static class WindowsContext
{
    public static SystemContext Current()
    {
        using var identity = WindowsIdentity.GetCurrent();
        using var self = Process.GetCurrentProcess();
        return new SystemContext(self.Id, Environment.ProcessPath ?? "", identity.User?.Value ?? "", self.SessionId,
            Environment.GetFolderPath(Environment.SpecialFolder.Windows));
    }
}

/// <summary>
/// Process discovery with a per-instance cache: the expensive checks (path, owner, signature) run once
/// for each new process, later refreshes only need the single enumeration call.
/// </summary>
public sealed class WindowsProcessSource : IProcessSource
{
    sealed record FileFacts(string Publisher, string Description, string Signer, SignatureState Signature);

    readonly Dictionary<(int, long), ProcessInfo> instances = [];
    readonly Dictionary<string, (DateTime Stamp, FileFacts Facts)> files = new(StringComparer.OrdinalIgnoreCase);
    readonly object sync = new();

    public long AvailableMemoryBytes() => SystemApi.Memory().Available;

    public IReadOnlyList<ProcessInfo> Snapshot()
    {
        lock (sync)
        {
            var raw = ProcessApi.Enumerate();
            var services = ServiceApi.ServiceProcessIds();
            var alive = new HashSet<(int, long)>(raw.Count);
            var result = new List<ProcessInfo>(raw.Count);

            foreach (var r in raw)
            {
                if (r.Pid == 0) continue;
                var key = (r.Pid, r.StartTime);
                alive.Add(key);
                if (!instances.TryGetValue(key, out var info))
                {
                    info = Inspect(r);
                    instances[key] = info;
                }
                result.Add(info with
                {
                    MemoryBytes = r.PrivateWorkingSet,
                    CpuTime = TimeSpan.FromTicks(r.CpuTicks),
                    // If the service list is unavailable, nothing can be proven to be an ordinary app.
                    IsService = services is null || services.Contains(r.Pid)
                });
            }

            foreach (var key in instances.Keys.Where(k => !alive.Contains(k)).ToList()) instances.Remove(key);
            if (files.Count > 512) files.Clear();
            return result;
        }
    }

    ProcessInfo Inspect(RawProcess r)
    {
        var security = ProcessApi.Inspect(r.Pid, r.StartTime);
        var facts = security.Path is null ? new FileFacts("", "", "", SignatureState.Unknown) : Facts(security.Path);
        return new ProcessInfo
        {
            Pid = r.Pid, ParentPid = r.ParentPid, StartTime = r.StartTime, SessionId = r.SessionId, Name = r.Name,
            Path = security.Path, OwnerSid = security.OwnerSid, IsCritical = security.IsCritical,
            IsProtectedProcess = security.IsProtected, QueryFailed = security.Failed,
            Publisher = facts.Publisher, Description = facts.Description, Signer = facts.Signer, Signature = facts.Signature
        };
    }

    FileFacts Facts(string path)
    {
        DateTime stamp;
        try { stamp = File.GetLastWriteTimeUtc(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { stamp = default; }
        if (files.TryGetValue(path, out var cached) && cached.Stamp == stamp) return cached.Facts;

        var publisher = "";
        var description = "";
        try
        {
            var version = FileVersionInfo.GetVersionInfo(path);
            publisher = version.CompanyName?.Trim() ?? "";
            description = version.FileDescription?.Trim() ?? "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        var signer = Signer(path, out var state);
        var facts = new FileFacts(publisher, description, signer, state);
        files[path] = (stamp, facts);
        return facts;
    }

    public static string Signer(string path, out SignatureState state)
    {
        var code = SignatureApi.Verify(path);
        state = code switch
        {
            0 => SignatureState.Valid,
            SignatureApi.NoSignature => SignatureState.Unsigned,
            SignatureApi.BadDigest or SignatureApi.Distrusted => SignatureState.Invalid,
            _ => SignatureState.Unknown // for example a chain that cannot be checked offline
        };
        if (state == SignatureState.Unsigned) return "";
        try
        {
#pragma warning disable SYSLIB0057 // there is no loader replacement for Authenticode signer certificates
            using var certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
#pragma warning restore SYSLIB0057
            return certificate.GetNameInfo(X509NameType.SimpleName, false);
        }
        catch (System.Security.Cryptography.CryptographicException) { return ""; }
    }
}
