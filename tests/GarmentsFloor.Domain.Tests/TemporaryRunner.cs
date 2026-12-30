// Stand-in for the few parts of xUnit these tests use. Delete this file once the xunit package can be restored:
// the tests themselves do not change.
using System.Reflection;

namespace Xunit;

[AttributeUsage(AttributeTargets.Method)] internal sealed class FactAttribute : Attribute;
[AttributeUsage(AttributeTargets.Method)] internal sealed class TheoryAttribute : Attribute;
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
internal sealed class InlineDataAttribute(params object[] data) : Attribute { public object[] Data { get; } = data; }

internal static class Assert
{
    public static void True(bool value) { if (!value) throw new InvalidOperationException("expected true"); }
    public static void Equal<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"expected {expected}, got {actual}"); }
    public static void Equal<T>(IEnumerable<T> expected, IEnumerable<T> actual) { if (!expected.SequenceEqual(actual)) throw new InvalidOperationException($"expected [{string.Join(",", expected)}], got [{string.Join(",", actual)}]"); }
    public static void Null(object? value) { if (value is not null) throw new InvalidOperationException($"expected null, got {value}"); }
    public static T Throws<T>(Action act) where T : Exception
    {
        try { act(); } catch (T e) { return e; }
        throw new InvalidOperationException($"expected {typeof(T).Name}");
    }
}

internal static class Program
{
    private static int Main()
    {
        int passed = 0, failed = 0;
        foreach (var method in Assembly.GetExecutingAssembly().GetTypes().SelectMany(t => t.GetMethods()))
        {
            var cases = method.GetCustomAttribute<FactAttribute>() is not null ? [Array.Empty<object>()] : method.GetCustomAttributes<InlineDataAttribute>().Select(d => d.Data).ToArray();
            foreach (var data in cases)
            {
                try
                {
                    var args = method.GetParameters().Select((p, i) => Convert.ChangeType(data[i], p.ParameterType, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                    if (method.Invoke(Activator.CreateInstance(method.DeclaringType!), args) is Task task) task.GetAwaiter().GetResult();
                    passed++;
                }
                catch (Exception e) { failed++; Console.WriteLine($"FAIL {method.Name}({string.Join(", ", data)}): {(e.InnerException ?? e).Message}"); }
            }
        }
        Console.WriteLine($"{passed} passed, {failed} failed");
        return failed;
    }
}
