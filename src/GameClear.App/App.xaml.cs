using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameClear.Infrastructure;

namespace GameClear.Desktop;

public partial class App : Application
{
    Mutex? mutex;
    EventWaitHandle? showSignal;
    RegisteredWaitHandle? showWait;
    MainViewModel model = null!;
    TrayIcon tray = null!;
    MainWindow? window;
    bool exiting;
    string shortcuts = "";

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Kept on this computer only; nothing is ever sent anywhere.
        DispatcherUnhandledException += (_, args) => Log(args.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log(args.ExceptionObject as Exception);
        var screenshots = e.Args is ["--screenshots", var folder] ? folder : null;

        mutex = new Mutex(true, @"Local\GameClear.Instance", out var first);
        showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\GameClear.Show");
        if (!first)
        {
            showSignal.Set();
            Shutdown();
            return;
        }
        showWait = ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) => Dispatcher.BeginInvoke(ShowMain), null, -1, false);

        model = new MainViewModel();
        model.Dialogs = new Dialogs(() => window);
        ApplyTheme(model.Settings.Theme);
        tray = new TrayIcon { Open = ShowMain, Menu = BuildMenu };
        model.SettingsChanged += OnSettingsChanged;
        SessionEnding += (_, _) => exiting = true; // never block Windows shutdown

        var minimized = e.Args.Contains("--minimized") || model.Settings.StartMinimized;
        if (!minimized) ShowMain();
        else model.SetVisible(false);
        RegisterShortcuts();
        await model.RefreshAsync();

        if (screenshots is not null) await CaptureAsync(screenshots);
    }

    static void Log(Exception? error)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Data);
            File.WriteAllText(Path.Combine(AppPaths.Data, "crash.log"), $"{DateTimeOffset.Now:O}\n{error}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    void ShowMain()
    {
        if (window is null)
        {
            window = new MainWindow { DataContext = model };
            window.Closing += (_, args) =>
            {
                if (exiting) return;
                args.Cancel = true;
                if (model.Settings.MinimizeToTray) window.Hide();
                else Dispatcher.BeginInvoke(Exit_);
            };
            window.IsVisibleChanged += (_, _) => model.SetVisible(window.IsVisible && window.WindowState != WindowState.Minimized);
            window.StateChanged += (_, _) => model.SetVisible(window.IsVisible && window.WindowState != WindowState.Minimized);
        }
        window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }

    ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();
        MenuItem Item(string header, Action action)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => action();
            return item;
        }
        menu.Items.Add(Item(Loc.T("Open"), ShowMain));
        menu.Items.Add(Item(Loc.T("CleanNow"), () => _ = model.CleanAsync()));
        var profiles = new MenuItem { Header = Loc.T("SwitchProfile") };
        foreach (var profile in model.Profiles.Profiles)
        {
            var item = Item(profile.Name.Replace("_", "__"), () => model.CurrentProfile = profile);
            item.IsChecked = profile == model.Profiles.Current;
            profiles.Items.Add(item);
        }
        menu.Items.Add(profiles);
        var pause = Item(Loc.T("Pause"), () => model.Paused = !model.Paused);
        pause.IsChecked = model.Paused;
        menu.Items.Add(pause);
        menu.Items.Add(Item(Loc.T("Settings"), () => { model.Page = "Settings"; ShowMain(); }));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(Loc.T("Exit"), Exit_));
        return menu;
    }

    void Exit_()
    {
        exiting = true;
        Shutdown();
    }

    void OnSettingsChanged()
    {
        ApplyTheme(model.Settings.Theme);
        RegisterShortcuts();
    }

    void RegisterShortcuts()
    {
        var s = model.Settings;
        var signature = string.Join('|', new[] { s.OpenKey, s.CleanKey, s.RestoreKey }.Select(k => $"{k.Enabled}{k.Gesture}"));
        if (signature == shortcuts) return;
        shortcuts = signature;
        var failed = tray.RegisterHotkeys(
        [
            (s.OpenKey, ShowMain),
            (s.CleanKey, () => _ = model.CleanAsync()),
            (s.RestoreKey, () => _ = model.RestoreAsync())
        ]);
        if (failed.Count > 0 && window is { IsVisible: true })
            model.Dialogs.Info(Loc.T("Shortcuts"), string.Format(Loc.T("HotkeyFailed"), string.Join(", ", failed)));
    }

    void ApplyTheme(string theme)
    {
        var light = theme == "light";
        void Brush(string key, string dark, string bright) =>
            Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(light ? bright : dark));
        Brush("Bg", "#0D0D0F", "#F7F7F9");
        Brush("Sidebar", "#111114", "#EFEFF3");
        Brush("Card", "#18181C", "#FFFFFF");
        Brush("Hover", "#222228", "#E9E7F4");
        Brush("Border", "#2A2A30", "#DCDCE3");
        Brush("Text", "#F5F5F7", "#18181C");
        Brush("Muted", "#909099", "#5F5F69");
        window?.ApplyTitleBar(!light);
    }

    /// <summary>Renders each page of the running application to PNG, for documentation.</summary>
    async Task CaptureAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        ShowMain();
        async Task Shot(string name, string page)
        {
            model.Page = page;
            await Task.Delay(1200);
            var view = (FrameworkElement)window!.Content;
            var image = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            image.Render(view);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using var file = File.Create(Path.Combine(folder, name + ".png"));
            png.Save(file);
        }
        await Task.Delay(2500);
        await model.RefreshAsync();
        foreach (var page in new[] { "Dashboard", "Applications", "Profiles", "History", "Settings" })
            await Shot(page.ToLowerInvariant(), page);
        model.Language = "fr";
        await Shot("dashboard-fr", "Dashboard");
        model.Language = "es";
        await Shot("settings-es", "Settings");
        Exit_();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        showWait?.Unregister(null);
        model?.Shutdown();
        tray?.Dispose();
        showSignal?.Dispose();
        mutex?.Dispose();
        base.OnExit(e);
    }
}
