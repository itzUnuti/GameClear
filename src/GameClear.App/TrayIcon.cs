using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using GameClear.Core;
using GameClear.Native;

namespace GameClear.Desktop;

/// <summary>Notification area icon and global shortcuts, both bound to one hidden window.</summary>
public sealed class TrayIcon : IDisposable
{
    const int Callback = 0x8001, Add = 0, Remove = 2;
    readonly HwndSource window;
    readonly int taskbarCreated = TrayApi.RegisterWindowMessage("TaskbarCreated");
    readonly IntPtr[] icon = new IntPtr[1];
    readonly Dictionary<int, Action> hotkeys = [];
    bool disposed;

    public Action? Open { get; set; }
    public Func<ContextMenu>? Menu { get; set; }

    public TrayIcon()
    {
        window = new HwndSource(new HwndSourceParameters("GameClear.Tray") { WindowStyle = 0, Width = 0, Height = 0 });
        window.AddHook(Hook);
        TrayApi.ExtractIconEx(Environment.ProcessPath!, 0, null, icon, 1);
        Show();
    }

    TrayApi.NotifyIconData Data(int flags) => new()
    {
        Size = Marshal.SizeOf<TrayApi.NotifyIconData>(), Window = window.Handle, Id = 1, Flags = flags,
        CallbackMessage = Callback, Icon = icon[0], Tip = "GameClear", Info = "", InfoTitle = ""
    };

    void Show()
    {
        var data = Data(1 | 2 | 4);
        TrayApi.Shell_NotifyIcon(Add, ref data);
    }

    IntPtr Hook(IntPtr handle, int message, IntPtr w, IntPtr l, ref bool handled)
    {
        if (message == taskbarCreated) Show(); // Explorer restarted
        else if (message == 0x0312 && hotkeys.TryGetValue((int)w, out var action)) { action(); handled = true; }
        else if (message == Callback)
        {
            var mouse = (int)l & 0xFFFF;
            if (mouse == 0x0203) Open?.Invoke();
            else if (mouse == 0x0205 && Menu?.Invoke() is { } menu)
            {
                TrayApi.SetForegroundWindow(window.Handle); // lets the menu close on an outside click
                menu.IsOpen = true;
            }
            handled = true;
        }
        return IntPtr.Zero;
    }

    /// <summary>Returns the gestures that could not be registered.</summary>
    public List<string> RegisterHotkeys(IEnumerable<(Hotkey Key, Action Action)> keys)
    {
        foreach (var id in hotkeys.Keys) TrayApi.UnregisterHotKey(window.Handle, id);
        hotkeys.Clear();
        var failed = new List<string>();
        var next = 1;
        foreach (var (key, action) in keys)
        {
            if (!key.Enabled) continue;
            if (Parse(key.Gesture) is { } gesture &&
                TrayApi.RegisterHotKey(window.Handle, next, (uint)gesture.Modifiers | 0x4000,
                    (uint)KeyInterop.VirtualKeyFromKey(gesture.Key)))
                hotkeys[next++] = action;
            else failed.Add(key.Gesture);
        }
        return failed;
    }

    static KeyGesture? Parse(string text)
    {
        try
        {
            return new KeyGestureConverter().ConvertFromInvariantString(text) is KeyGesture g &&
                   g.Modifiers != ModifierKeys.None && g.Key != Key.None ? g : null;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or FormatException) { return null; }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        RegisterHotkeys([]);
        var data = Data(0);
        TrayApi.Shell_NotifyIcon(Remove, ref data);
        if (icon[0] != IntPtr.Zero) ShellApi.DestroyIcon(icon[0]);
        window.Dispose();
    }
}
