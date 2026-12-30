namespace GarmentsFloor.Domain.Sewing;

/// <summary>One sewing step. SMV is the standard time in minutes for one piece.</summary>
public sealed record Operation(int Sequence, string Name, string Machine, decimal Smv);

/// <summary>Operators who share the same work. More than one operation when a person covers several steps.</summary>
public sealed record Station(IReadOnlyList<Operation> Operations, int Operators)
{
    public decimal Smv => Operations.Sum(o => o.Smv);
    /// <summary>Minutes between two finished pieces when everyone works at standard speed.</summary>
    public decimal Cycle => Smv / Operators;
}

public sealed record LinePlan(IReadOnlyList<Station> Stations)
{
    public int Operators => Stations.Sum(s => s.Operators);
    public decimal Smv => Stations.Sum(s => s.Smv);
    public Station Bottleneck => Stations.MaxBy(s => s.Cycle)!;
    /// <summary>The line can only be as fast as its slowest station.</summary>
    public decimal PiecesPerHour => 60 / Bottleneck.Cycle;
    /// <summary>Share of the operators' time spent sewing instead of waiting for the bottleneck.</summary>
    public decimal BalanceEfficiency => Smv / (Operators * Bottleneck.Cycle);
}

public static class LineBalancer
{
    /// <summary>
    /// Seats operators so that the slowest station is as fast as possible. When there are fewer people than
    /// steps, neighbouring steps on the same machine are joined first, since nobody can sew on two machines at once.
    /// </summary>
    public static LinePlan Balance(IReadOnlyList<Operation> operations, int operators)
    {
        if (operations.Count == 0) throw new RuleException("line.noOperations");
        if (operations.Any(o => o.Smv <= 0)) throw new RuleException("line.smv");
        if (operators < 1) throw new RuleException("line.noOperators");

        var groups = operations.OrderBy(o => o.Sequence).Select(o => new List<Operation> { o }).ToList();
        while (groups.Count > operators)
        {
            var at = Enumerable.Range(0, groups.Count - 1).Where(i => groups[i][0].Machine == groups[i + 1][0].Machine)
                .Select(i => (int?)i).MinBy(i => groups[i!.Value].Sum(o => o.Smv) + groups[i.Value + 1].Sum(o => o.Smv));
            if (at is not { } join) throw new RuleException("line.tooFewOperators", groups.Count);
            groups[join].AddRange(groups[join + 1]);
            groups.RemoveAt(join + 1);
        }

        // Giving each spare operator to the slowest station is optimal: no other seat can speed up the line.
        var seats = Enumerable.Repeat(1, groups.Count).ToArray();
        var smv = groups.Select(g => g.Sum(o => o.Smv)).ToArray();
        for (var spare = operators - groups.Count; spare > 0; spare--)
        {
            seats[Enumerable.Range(0, seats.Length).MaxBy(i => smv[i] / seats[i])]++;
        }
        return new([.. groups.Select((g, i) => new Station(g, seats[i]))]);
    }
}
