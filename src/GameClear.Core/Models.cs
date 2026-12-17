namespace GameClear.Core;

public enum SignatureState { Unknown, Unsigned, Valid, Invalid }

/// <summary>Facts about one process. Deliberately holds no window titles or command lines.</summary>
public sealed record ProcessInfo
{
    public required int Pid { get; init; }
    /// <summary>Creation time as a FILETIME; together with Pid it identifies one process instance.</summary>
    public required long StartTime { get; init; }
    public int ParentPid { get; init; }
    public string Name { get; init; } = "";
    public string? Path { get; init; }
    public string? OwnerSid { get; init; }
    public int SessionId { get; init; }
    public bool IsCritical { get; init; }
    public bool IsProtectedProcess { get; init; }
    public bool IsService { get; init; }
    /// <summary>True when any security-relevant query failed.</summary>
    public bool QueryFailed { get; init; }
    public string Publisher { get; init; } = "";
    public string Signer { get; init; } = "";
    public string Description { get; init; } = "";
    public SignatureState Signature { get; init; }
    public long MemoryBytes { get; init; }
    public TimeSpan CpuTime { get; init; }
}

public enum ProtectionReason
{
    None, Self, SystemProcess, Unverified, OtherUser, OtherSession, Critical, ProtectedProcess,
    Service, WindowsComponent, Security, AntiCheat, Hardware, AudioNetwork, BadSignature
}

public sealed record AppGroup(
    string Id, string Name, string Publisher, string Path,
    IReadOnlyList<ProcessInfo> Processes, ProtectionReason Protection)
{
    public bool IsProtected => Protection != ProtectionReason.None;
    public long MemoryBytes => Processes.Sum(p => p.MemoryBytes);
}

public sealed record SystemContext(
    int OwnPid, string OwnPath, string UserSid, int SessionId, string WindowsDirectory);
