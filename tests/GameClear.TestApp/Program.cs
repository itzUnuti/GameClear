using System.Windows;

namespace GameClear.TestApp;

/// <summary>A disposable target for the integration tests. It exits by itself after two minutes.</summary>
public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var mode = args.Length > 0 ? args[0] : "window";
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += (_, _) =>
        {
            var window = new Window { Width = 240, Height = 120, Title = "GameClear test target", ShowActivated = false };
            if (mode == "window") window.Closed += (_, _) => app.Shutdown();
            // "refuse" behaves like an application showing a save prompt: it stays open.
            if (mode == "refuse") window.Closing += (_, e) => e.Cancel = true;
            if (mode != "tray") window.Show();
            else new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
            _ = Task.Delay(TimeSpan.FromMinutes(2)).ContinueWith(_ => Environment.Exit(0));
        };
        app.Run();
    }
}
