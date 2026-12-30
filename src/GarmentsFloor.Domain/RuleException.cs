namespace GarmentsFloor.Domain;

/// <summary>A rule of the factory was broken. The code is translated for the reader; the values fill the sentence.</summary>
public sealed class RuleException(string code, params object[] values) : Exception($"{code}({string.Join(", ", values)})")
{
    public string Code { get; } = code;
    public IReadOnlyList<object> Values { get; } = values;
}
