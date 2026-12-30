namespace GarmentsFloor.Domain.Cutting;

public sealed record SizeQuantity(string Size, int Pieces);

/// <summary>One lay: a stack of fabric plies cut once with a marker that holds each size a number of times.</summary>
public sealed record Lay(int Number, int Plies, IReadOnlyList<SizeQuantity> Marker)
{
    public int Pieces => Plies * Marker.Sum(m => m.Pieces);
}

public static class CutPlanner
{
    /// <summary>
    /// Splits an order into lays that cut exactly what was ordered. Each step takes the lay that yields the most
    /// pieces from what is left, because every extra lay costs another spreading and another marker.
    /// </summary>
    public static IReadOnlyList<Lay> Plan(IReadOnlyList<SizeQuantity> order, int maxPlies, int maxGarmentsPerMarker)
    {
        if (maxPlies < 1 || maxGarmentsPerMarker < 1) throw new RuleException("cut.limits");
        if (order.Any(o => o.Pieces < 0)) throw new RuleException("cut.negative");
        if (order.Select(o => o.Size).Distinct().Count() != order.Count) throw new RuleException("cut.sizeTwice");

        var left = order.Select(o => o.Pieces).ToArray();
        var lays = new List<Lay>();
        while (left.Max() > 0)
        {
            var (plies, ratio) = BestLay(left, maxPlies, maxGarmentsPerMarker);
            var marker = new List<SizeQuantity>();
            for (var i = 0; i < left.Length; i++)
            {
                if (ratio[i] == 0) continue;
                left[i] -= plies * ratio[i];
                marker.Add(new(order[i].Size, ratio[i]));
            }
            lays.Add(new(lays.Count + 1, plies, marker));
        }
        return lays;
    }

    private static (int Plies, int[] Ratio) BestLay(int[] left, int maxPlies, int maxGarments)
    {
        var best = (Plies: 0, Ratio: Array.Empty<int>(), Pieces: 0);
        for (var plies = Math.Min(maxPlies, left.Max()); plies >= 1; plies--)
        {
            var ratio = left.Select(l => l / plies).ToArray();
            // Too wide for the table: take garments off the sizes that have the most left to cut.
            for (var over = ratio.Sum() - maxGarments; over > 0; over--) ratio[Array.IndexOf(ratio, ratio.Max())]--;
            var pieces = plies * ratio.Sum();
            // On a tie the deeper lay wins, since it was tried first and needs the shorter marker.
            if (pieces > best.Pieces) best = (plies, ratio, pieces);
        }
        return (best.Plies, best.Ratio);
    }
}
