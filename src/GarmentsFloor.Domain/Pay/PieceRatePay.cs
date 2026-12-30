namespace GarmentsFloor.Domain.Pay;

/// <summary>Good pieces one operator finished on one operation, at a rate in paisa for a dozen.</summary>
public sealed record PieceWork(string Operation, int Pieces, int PaisaPerDozen);

public sealed record PayResult(long Earned, long Guaranteed)
{
    public long TopUp => Math.Max(0, Guaranteed - Earned);
    public long Total => Earned + TopUp;
}

public static class PieceRatePay
{
    /// <summary>
    /// Adds up the work before rounding once, in the worker's favour. Rounding every scan would quietly
    /// lose up to a paisa each time, hundreds of times a day. Pay never drops below the guaranteed wage for days attended.
    /// </summary>
    public static PayResult Calculate(IEnumerable<PieceWork> work, long guaranteedForPeriod, int daysAttended, int daysInPeriod)
    {
        if (daysInPeriod < 1 || daysAttended < 0 || daysAttended > daysInPeriod) throw new RuleException("pay.days");
        var perDozen = 0L;
        foreach (var w in work)
        {
            if (w.Pieces < 0 || w.PaisaPerDozen < 0) throw new RuleException("pay.negative", w.Operation);
            perDozen += (long)w.Pieces * w.PaisaPerDozen;
        }
        return new(RoundUp(perDozen, 12), RoundUp(guaranteedForPeriod * daysAttended, daysInPeriod));
    }

    private static long RoundUp(long value, long by) => (value + by - 1) / by;
}
