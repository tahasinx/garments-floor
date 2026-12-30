namespace GarmentsFloor.Domain.Quality;

public sealed record SamplingPlan(char Letter, int SampleSize, int Accept)
{
    public int Reject => Accept + 1;
    public bool Passes(int defects) => defects <= Accept;
}

/// <summary>
/// Final inspection by ISO 2859-1: single sampling, normal inspection, general level II.
/// The printed table is a diagonal. Each step to a stricter AQL moves the same column of acceptance
/// numbers one letter down, so one column and an offset reproduce all of it, arrows included.
/// </summary>
public static class Aql
{
    private const string Letters = "ABCDEFGHJKLMNPQ";
    private static readonly int[] LotUpTo = [8, 15, 25, 50, 90, 150, 280, 500, 1_200, 3_200, 10_000, 35_000, 150_000, 500_000, int.MaxValue];
    private static readonly int[] Samples = [2, 3, 5, 8, 13, 20, 32, 50, 80, 125, 200, 315, 500, 800, 1_250];
    /// <summary>Acceptance numbers from the first usable letter on. Null is an arrow in the printed table.</summary>
    private static readonly int?[] Column = [0, null, null, 1, 2, 3, 5, 7, 10, 14, 21];
    private static readonly decimal[] Levels = [6.5m, 4.0m, 2.5m, 1.5m, 1.0m];

    public static SamplingPlan PlanFor(int lotSize, decimal aql)
    {
        if (lotSize < 2) throw new RuleException("aql.lot");
        var offset = Array.IndexOf(Levels, aql);
        if (offset < 0) throw new RuleException("aql.level", aql);

        var row = Math.Clamp(Array.FindIndex(LotUpTo, max => lotSize <= max) - offset, 0, Column.Length - 1);
        // The first arrow points up to the plan that accepts none, the second points down to the plan that accepts one.
        if (Column[row] is null) row += row == 1 ? -1 : 1;
        var letter = row + offset;
        // A sample as large as the lot means checking every piece.
        return new(Letters[letter], Math.Min(Samples[letter], lotSize), Column[row]!.Value);
    }
}
