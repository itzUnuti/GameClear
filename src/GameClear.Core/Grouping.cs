using System.Text.RegularExpressions;

namespace GameClear.Core;

public static partial class AppGrouper
{
    [GeneratedRegex(@"\\(app-)?\d+(\.\d+){1,3}(?=\\)")]
    private static partial Regex VersionFolder();

    [GeneratedRegex(@"(\\windowsapps\\[^\\_]+)_[^\\]*?__([a-z0-9]+)(?=\\)")]
    private static partial Regex PackageFolder();

    /// <summary>Stable identity of an executable: survives restarts and in-place version updates.</summary>
    public static string IdentityOf(ProcessInfo p)
    {
        if (string.IsNullOrEmpty(p.Path)) return $"unverified:{p.Name.ToLowerInvariant()}";
        var path = ProtectionEngine.Normalize(p.Path);
        path = PackageFolder().Replace(path, "$1_$2");
        return VersionFolder().Replace(path, @"\*");
    }

    public static IReadOnlyList<AppGroup> Group(IReadOnlyCollection<ProcessInfo> processes, ProtectionEngine engine)
    {
        var byPid = processes.ToDictionary(p => p.Pid);
        return processes
            .GroupBy(p => IdentityOf(Root(p, byPid)))
            .Select(g =>
            {
                var members = g.ToList();
                var main = members.FirstOrDefault(p => IdentityOf(p) == g.Key) ?? members[0];
                // One protected member protects the whole application.
                var protection = members.Select(engine.Classify).FirstOrDefault(r => r != ProtectionReason.None);
                var name = !string.IsNullOrWhiteSpace(main.Description) ? main.Description.Trim()
                    : System.IO.Path.GetFileNameWithoutExtension(main.Name);
                var publisher = main.Signer.Length > 0 ? main.Signer : main.Publisher;
                return new AppGroup(g.Key, name, publisher, main.Path ?? "", members, protection);
            })
            .ToList();
    }

    /// <summary>
    /// Walks up to a parent only when the child is a helper of the same application: same publisher,
    /// installed below the parent's folder, and not a game inside a launcher library.
    /// </summary>
    static ProcessInfo Root(ProcessInfo p, Dictionary<int, ProcessInfo> byPid)
    {
        for (var depth = 0; depth < 16; depth++)
        {
            if (p.Path is null || !byPid.TryGetValue(p.ParentPid, out var parent) || parent.Path is null) break;
            if (parent.StartTime > p.StartTime) break; // the parent PID was reused
            var child = ProtectionEngine.Normalize(p.Path);
            var parentPath = ProtectionEngine.Normalize(parent.Path);
            var folder = parentPath[..Math.Max(0, parentPath.LastIndexOf('\\'))];
            if (folder.Length < 4 || !ProtectionEngine.IsUnder(child, folder)) break;
            var relative = child[folder.Length..];
            if (relative.Contains(@"\steamapps\") || relative.Contains(@"\games\")) break;
            var samePublisher = p.Signer == parent.Signer && p.Publisher == parent.Publisher;
            if (child != parentPath && !samePublisher) break;
            p = parent;
        }
        return p;
    }
}
