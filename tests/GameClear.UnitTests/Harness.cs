using System.Reflection;

// A tiny test runner, so the project has no third-party packages at all.
[AttributeUsage(AttributeTargets.Method)]
public sealed class TestAttribute : Attribute;

public static class Check
{
    public static void True(bool value, string what = "expected true")
    {
        if (!value) throw new Exception(what);
    }
    public static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}");
    }
    public static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"expected {typeof(T).Name}");
    }
}

public static class Program
{
    public static async Task<int> Main()
    {
        int passed = 0, failed = 0;
        var tests = Assembly.GetExecutingAssembly().GetTypes()
            .SelectMany(t => t.GetMethods()).Where(m => m.GetCustomAttribute<TestAttribute>() is not null);
        foreach (var test in tests)
        {
            var name = $"{test.DeclaringType!.Name}.{test.Name}";
            try
            {
                var instance = test.IsStatic ? null : Activator.CreateInstance(test.DeclaringType);
                if (test.Invoke(instance, null) is Task task) await task.WaitAsync(TimeSpan.FromSeconds(90));
                passed++;
                Console.WriteLine($"PASS {name}");
            }
            catch (Exception e)
            {
                failed++;
                Console.WriteLine($"FAIL {name}: {(e is TargetInvocationException t ? t.InnerException : e)}");
            }
        }
        Console.WriteLine($"{passed} passed, {failed} failed");
        return failed == 0 && passed > 0 ? 0 : 1;
    }
}
