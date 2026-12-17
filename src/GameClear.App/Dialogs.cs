using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GameClear.Desktop;

public interface IDialogs
{
    bool Confirm(string title, string message);
    void Info(string title, string message);
    void Report(string title, string message);
    string? Prompt(string title, string label, string initial);
}

public sealed class Dialogs(Func<Window?> owner) : IDialogs
{
    public bool Confirm(string title, string message) => Show(title, message, true, null).Ok;
    public void Info(string title, string message) => Show(title, message, false, null);
    public void Report(string title, string message) => Show(title, message, false, null);
    public string? Prompt(string title, string label, string initial)
    {
        var (ok, text) = Show(title, label, true, initial);
        return ok ? text : null;
    }

    (bool Ok, string Text) Show(string title, string message, bool canCancel, string? input)
    {
        var window = new Window
        {
            Title = title, Width = 460, SizeToContent = SizeToContent.Height, MaxHeight = 620,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            FontFamily = (System.Windows.Media.FontFamily)Application.Current.Resources["Font"]
        };
        window.SetResourceReference(Control.BackgroundProperty, "Bg");
        window.SetResourceReference(Control.ForegroundProperty, "Text");
        if (owner() is { IsVisible: true } parent)
        {
            window.Owner = parent;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            window.Topmost = true;
        }

        var box = new TextBox { Text = input ?? "", Margin = new Thickness(0, 10, 0, 0), MaxLength = 60 };
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        if (input is not null) body.Children.Add(box);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        if (canCancel) buttons.Children.Add(new Button { Content = Loc.T("Cancel"), IsCancel = true, MinWidth = 90, Margin = new Thickness(0, 0, 8, 0) });
        var ok = new Button { Content = "OK", IsDefault = !canCancel || input is not null, IsCancel = !canCancel, MinWidth = 90 };
        ok.Click += (_, _) => window.DialogResult = true;
        buttons.Children.Add(ok);

        var root = new DockPanel { Margin = new Thickness(22) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        window.Content = root;
        window.Loaded += (_, _) =>
        {
            if (input is not null) { box.SelectAll(); Keyboard.Focus(box); }
        };
        return (window.ShowDialog() == true, box.Text);
    }
}
