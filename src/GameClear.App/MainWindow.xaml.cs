using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using GameClear.Native;

namespace GameClear.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not MainViewModel model) return;
            model.PropertyChanged += OnModelChanged;
            ShowPage(model.Page);
        };
        SearchBox.TextChanged += (_, _) =>
            SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SourceInitialized += (_, _) => ApplyTitleBar(((MainViewModel)DataContext).Settings.Theme == "dark");
    }

    public void ApplyTitleBar(bool dark)
    {
        var handle = new WindowInteropHelper(this).Handle;
        var value = dark ? 1 : 0;
        if (handle != IntPtr.Zero) TrayApi.DwmSetWindowAttribute(handle, 20, ref value, sizeof(int));
    }

    void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.Page)) ShowPage(((MainViewModel)sender!).Page);
    }

    void ShowPage(string name)
    {
        foreach (var page in Pages.Children.OfType<Grid>())
            page.Visibility = page.Name == name ? Visibility.Visible : Visibility.Collapsed;
        if (FindName("Nav" + name) is RadioButton nav) nav.IsChecked = true;
        // A short fade, skipped when Windows animations are off or the window is hidden.
        if (IsVisible && SystemParameters.ClientAreaAnimation && FindName(name) is Grid current)
            current.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));
    }
}
