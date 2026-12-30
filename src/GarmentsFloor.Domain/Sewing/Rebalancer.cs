namespace GarmentsFloor.Domain.Sewing;

/// <summary>A person on the line: how fast they really are, and which machines they can sit at.</summary>
public sealed record Sewer(int Id, double Efficiency, IReadOnlySet<string> Machines);
public sealed record Move(int OperatorId, int From, int To);
public sealed record Rebalance(double Before, double After, IReadOnlyDictionary<int, double> CapacityBefore, IReadOnlyDictionary<int, double> CapacityAfter, IReadOnlyList<Move> Moves);

public static class Rebalancer
{
    private const double WorthIt = 1.03;

    /// <summary>
    /// Looks for the few changes of seat that speed the line up most. It starts from where people sit now, because
    /// every move costs time: a perfect plan that seats twenty people afresh is worth less than two good swaps.
    /// </summary>
    public static Rebalance Suggest(IReadOnlyList<Operation> steps, IReadOnlyList<Sewer> people, IReadOnlyDictionary<int, int> seats, int maxMoves = 4)
    {
        if (steps.Count == 0) throw new RuleException("line.noOperations");
        if (people.Count < steps.Count) throw new RuleException("rebalance.tooFew", steps.Count);

        var byId = people.ToDictionary(p => p.Id);
        var step = steps.ToDictionary(s => s.Sequence);
        var now = people.ToDictionary(p => p.Id, p => seats.TryGetValue(p.Id, out var at) && step.ContainsKey(at) ? at : 0);
        var start = new Dictionary<int, int>(now);
        var before = Capacity(now);

        while (true)
        {
            var current = Order(Capacity(now));
            (double[] Score, Dictionary<int, int>? Seats) best = (current, null);
            foreach (var person in people)
            {
                foreach (var target in steps)
                {
                    if (target.Sequence == now[person.Id] || !person.Machines.Contains(target.Machine)) continue;
                    Try(new(now) { [person.Id] = target.Sequence });
                    // A straight swap keeps both steps staffed.
                    foreach (var other in people)
                    {
                        if (now[other.Id] != target.Sequence || now[person.Id] == 0 || !other.Machines.Contains(step[now[person.Id]].Machine)) continue;
                        Try(new(now) { [person.Id] = target.Sequence, [other.Id] = now[person.Id] });
                    }
                }
            }
            if (best.Seats is null) break;
            now = best.Seats;

            void Try(Dictionary<int, int> seating)
            {
                if (seating.Count(s => s.Value != start[s.Key]) > maxMoves) return;
                var score = Order(Capacity(seating));
                if (Better(score, best.Score)) best = (score, seating);
            }
        }
        // Every change of seat costs time. Moves that do not lift the slowest step are taken back, and a gain
        // too small to notice is no reason to disturb anybody.
        foreach (var id in now.Keys.Where(id => now[id] != start[id]).ToList())
        {
            var without = new Dictionary<int, int>(now) { [id] = start[id] };
            if (Capacity(without).Values.Min() >= Capacity(now).Values.Min() - 1e-9) now = without;
        }
        if (Capacity(now).Values.Min() < before.Values.Min() * WorthIt) now = start;
        var after = Capacity(now);
        return new(before.Values.Min(), after.Values.Min(), before, after,
            [.. people.Where(p => now[p.Id] != start[p.Id]).Select(p => new Move(p.Id, start[p.Id], now[p.Id]))]);

        Dictionary<int, double> Capacity(Dictionary<int, int> seating)
        {
            var hour = steps.ToDictionary(s => s.Sequence, _ => 0.0);
            foreach (var (id, at) in seating) if (at != 0) hour[at] += 60 * byId[id].Efficiency / (double)step[at].Smv;
            return hour;
        }
    }

    /// <summary>Slowest step first. Comparing whole lists lets a search improve the second slowest step too.</summary>
    private static double[] Order(Dictionary<int, double> capacity) => [.. capacity.Values.Order()];

    private static bool Better(double[] a, double[] b)
    {
        for (var i = 0; i < a.Length; i++)
        {
            // Less than half a piece an hour is not worth getting up for.
            if (a[i] > b[i] + 0.5) return true;
            if (a[i] < b[i] - 1e-9) return false;
        }
        return false;
    }
}
