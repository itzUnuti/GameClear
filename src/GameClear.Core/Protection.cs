namespace GameClear.Core;

/// <summary>
/// The safety layer. It takes no settings or profile as input, so no configuration can weaken it.
/// Name lists only ever add protection; they are never used to make a process closable.
/// </summary>
public sealed class ProtectionEngine(SystemContext context)
{
    static readonly string[] SecurityVendors =
    [
        "microsoft windows", "avast", "avg technologies", "avira", "bitdefender", "eset", "kaspersky",
        "mcafee", "malwarebytes", "norton", "nortonlifelock", "gen digital", "symantec", "sophos",
        "trend micro", "crowdstrike", "sentinelone", "sentinel labs", "webroot", "f-secure", "withsecure",
        "panda security", "g data", "comodo", "check point", "cylance", "carbon black", "qihoo",
        "zonealarm", "emsisoft", "drweb", "doctor web", "fortinet", "cisco", "palo alto", "zscaler"
    ];
    static readonly string[] AntiCheat =
    [
        "easyanticheat", "easy anti-cheat", "battleye", "beservice", "riot vanguard", @"\vgc.exe", @"\vgtray.exe",
        "faceit", "esea", "punkbuster", "pnkbstr", "xigncode", "nprotect", "gameguard", "mhyprot",
        "anticheat", "anti-cheat", "equ8", "ricochet"
    ];
    static readonly string[] HardwareVendors =
    [
        "nvidia", "advanced micro devices", "amd inc", "intel", "realtek", "qualcomm", "mediatek", "broadcom",
        "synaptics", "elan microelectronics", "conexant", "asustek", "micro-star", "gigabyte", "asrock",
        "lenovo", "dell", "hewlett", "hp inc", "acer", "logitech", "razer", "corsair", "steelseries",
        "wacom", "alienware", "marvell", "killer"
    ];
    static readonly string[] AudioNetworkVendors =
    [
        "dolby", "dts,", "waves audio", "nahimic", "a-volute", "vb-audio", "focusrite", "elgato",
        "openvpn", "wireguard", "nordvpn", "nordsec", "expressvpn", "proton", "mullvad", "tailscale",
        "zerotier", "cloudflare", "surfshark", "private internet access"
    ];

    public ProtectionReason Classify(ProcessInfo p)
    {
        if (p.Pid == context.OwnPid || SamePath(p.Path, context.OwnPath)) return ProtectionReason.Self;
        if (p.Pid <= 4) return ProtectionReason.SystemProcess;
        if (p.QueryFailed || string.IsNullOrEmpty(p.Path) || string.IsNullOrEmpty(p.OwnerSid) || p.StartTime <= 0)
            return ProtectionReason.Unverified;
        if (!string.Equals(p.OwnerSid, context.UserSid, StringComparison.OrdinalIgnoreCase)) return ProtectionReason.OtherUser;
        if (p.SessionId != context.SessionId) return ProtectionReason.OtherSession;
        if (p.IsCritical) return ProtectionReason.Critical;
        if (p.IsProtectedProcess) return ProtectionReason.ProtectedProcess;
        if (p.IsService) return ProtectionReason.Service;

        var path = Normalize(p.Path);
        if (IsUnder(path, Normalize(context.WindowsDirectory))) return ProtectionReason.WindowsComponent;
        if (path.Contains(@"\windows defender") || path.Contains(@"\windows security")) return ProtectionReason.Security;
        if (p.Signature == SignatureState.Invalid) return ProtectionReason.BadSignature;

        var identity = string.Join('|', path, p.Description, p.Publisher, p.Signer).ToLowerInvariant();
        if (AntiCheat.Any(identity.Contains)) return ProtectionReason.AntiCheat;

        var vendor = $"|{p.Publisher}|{p.Signer}".ToLowerInvariant();
        if (Matches(vendor, SecurityVendors)) return ProtectionReason.Security;
        if (Matches(vendor, HardwareVendors)) return ProtectionReason.Hardware;
        if (Matches(vendor, AudioNetworkVendors)) return ProtectionReason.AudioNetwork;
        return ProtectionReason.None;
    }

    // Vendor names must start a publisher field, so "intel" does not match "Acme Intelligence Ltd" mid-string.
    static bool Matches(string vendor, string[] names) =>
        names.Any(n =>
        {
            for (var i = vendor.IndexOf('|' + n, StringComparison.Ordinal); i >= 0;
                 i = vendor.IndexOf('|' + n, i + 1, StringComparison.Ordinal))
            {
                var end = i + 1 + n.Length;
                if (end >= vendor.Length || !char.IsLetter(vendor[end])) return true;
            }
            return false;
        });

    public static string Normalize(string path) => path.Replace('/', '\\').TrimEnd('\\').ToLowerInvariant();
    public static bool IsUnder(string path, string directory) =>
        directory.Length > 0 && path.StartsWith(directory + "\\", StringComparison.Ordinal);
    static bool SamePath(string? a, string b) => a is not null && b.Length > 0 && Normalize(a) == Normalize(b);
}
