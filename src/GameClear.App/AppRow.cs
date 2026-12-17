using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameClear.Core;
using GameClear.Native;

namespace GameClear.Desktop;

public static class Icons
{
    static readonly LruCache<string, ImageSource?> Cache = new(128);

    public static ImageSource? For(string path) => path.Length == 0 ? null : Cache.GetOrAdd(path, Load);

    static ImageSource? Load(string path)
    {
        var icon = ShellApi.FileIcon(path);
        if (icon == IntPtr.Zero) return null;
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally { ShellApi.DestroyIcon(icon); }
    }
}

public sealed class AppRow(string id, Action<AppRow, bool> keepChanged) : Observable
{
    string name = "", publisher = "", path = "";
    double cpu;
    long memory;
    int count;
    bool kept = true;
    ProtectionReason protection;

    public string Id { get; } = id;
    public string Name { get => name; private set => Set(ref name, value); }
    public string Publisher { get => publisher; private set => Set(ref publisher, value); }
    public string Path { get => path; private set => Set(ref path, value); }
    public double Cpu { get => cpu; private set { if (Set(ref cpu, value)) Raise(nameof(CpuText)); } }
    public long MemoryBytes { get => memory; private set { if (Set(ref memory, value)) Raise(nameof(RamText)); } }
    public int ProcessCount { get => count; private set => Set(ref count, value); }
    public string CpuText => $"{Cpu:0.0} %";
    public string RamText => Format.Bytes(MemoryBytes);
    /// <summary>Resolved only when a virtualised row actually displays it.</summary>
    public ImageSource? Icon => Icons.For(Path);
    public bool IsProtected => protection != ProtectionReason.None;
    public bool CanToggle => !IsProtected;
    public string ProtectionText => Loc.T(protection.ToString());
    public bool Marked => !IsProtected && !IsKept;

    public bool IsKept
    {
        get => IsProtected || kept;
        set
        {
            if (IsProtected || kept == value) return;
            kept = value;
            Raise();
            Raise(nameof(Marked));
            keepChanged(this, value);
        }
    }

    public void Update(AppGroup app, double cpuPercent, bool keep)
    {
        Name = app.Name;
        Publisher = app.Publisher.Length > 0 ? app.Publisher : Loc.T("Unknown");
        if (Path != app.Path) { Path = app.Path; Raise(nameof(Icon)); }
        Cpu = Math.Round(cpuPercent, 1);
        MemoryBytes = app.MemoryBytes;
        ProcessCount = app.Processes.Count;
        if (protection != app.Protection)
        {
            protection = app.Protection;
            Raise(nameof(IsProtected));
            Raise(nameof(CanToggle));
            Raise(nameof(ProtectionText));
        }
        kept = keep;
        Raise(nameof(IsKept));
        Raise(nameof(Marked));
    }

    public void Relocalize() => Raise(nameof(ProtectionText));
}
