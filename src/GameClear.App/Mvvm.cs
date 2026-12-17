using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using GameClear.Core;

namespace GameClear.Desktop;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }
}

public sealed class Command(Action<object?> run, Func<object?, bool>? can = null) : ICommand
{
    public Command(Action run) : this(_ => run()) { }
    public bool CanExecute(object? parameter) => can?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => run(parameter);
    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
}

/// <summary>Live localisation: XAML binds to the indexer.</summary>
public sealed class Loc : Observable
{
    public static Loc Instance { get; } = new();
    public string Language { get; private set; } = "en";
    public string this[string key] => Strings.Get(Language, key);
    public static string T(string key) => Instance[key];
    public void Use(string language)
    {
        Language = language;
        Raise("Item[]");
    }
}

public static class Format
{
    public static string Bytes(long bytes)
    {
        var sign = bytes < 0 ? "-" : "";
        var value = Math.Abs((double)bytes) / (1024 * 1024);
        return value >= 1024 ? $"{sign}{value / 1024:0.0} GB" : $"{sign}{value:0} MB";
    }
}
