namespace GarmentsFloor.Domain.Sewing;

public sealed record Scan(int Sequence, int OperatorId, int Good, int Rejected, DateTimeOffset At);

/// <summary>
/// Follows one bundle through its operations. A step can never report more pieces than the step before it
/// passed on, which is what stops the same work from being scanned, and paid, twice.
/// </summary>
public sealed class BundleRoute(int pieces, IEnumerable<int> sequences)
{
    private readonly int[] _steps = [.. sequences.Order()];
    private readonly List<Scan> _scans = [];

    public IReadOnlyList<Scan> Scans => _scans;
    public int Finished => PassedBy(_steps[^1]);
    public int Rejected => _scans.Sum(s => s.Rejected);
    public bool IsComplete => Finished + Rejected == pieces;

    /// <summary>Pieces waiting at a step: passed on by the step before, not yet handled here.</summary>
    public int WaitingAt(int sequence)
    {
        var index = Array.IndexOf(_steps, sequence);
        if (index < 0) throw new RuleException("scan.notOnRoute", sequence);
        var arrived = index == 0 ? pieces : PassedBy(_steps[index - 1]);
        return arrived - _scans.Where(s => s.Sequence == sequence).Sum(s => s.Good + s.Rejected);
    }

    public Scan Record(int sequence, int operatorId, int good, int rejected, DateTimeOffset at)
    {
        if (good < 0 || rejected < 0 || good + rejected == 0) throw new RuleException("scan.quantity");
        var waiting = WaitingAt(sequence);
        if (good + rejected > waiting) throw new RuleException("scan.tooMany", waiting);
        var scan = new Scan(sequence, operatorId, good, rejected, at);
        _scans.Add(scan);
        return scan;
    }

    private int PassedBy(int sequence) => _scans.Where(s => s.Sequence == sequence).Sum(s => s.Good);
}
