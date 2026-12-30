namespace GarmentsFloor.Domain.Sewing;

/// <summary>
/// How quickly a line gets used to a new style. Day one runs at a share of the line's full speed, and the gap
/// closes by the same proportion every day after that.
/// </summary>
public sealed record LearningCurve(double Start, double Days)
{
    /// <summary>What is assumed about a style nobody has sewn yet.</summary>
    public static readonly LearningCurve Usual = new(0.5, 3);

    /// <summary>Share of full speed on this working day, counted from one.</summary>
    public double At(int day) => 1 - (1 - Start) * Math.Exp(-(Math.Max(1, day) - 1) / Days);
}

/// <summary>Level is the efficiency the line settles at once it knows the style.</summary>
public sealed record LearnedCurve(LearningCurve Curve, double Level)
{
    public const int DaysNeeded = 3;

    /// <summary>
    /// Finds the curve that comes closest to what the line really did each day. For every shape the best level
    /// has an exact answer, so only the two shape values are tried out.
    /// </summary>
    public static LearnedCurve? Fit(IReadOnlyList<double> dailyEfficiency)
    {
        if (dailyEfficiency.Count < DaysNeeded || dailyEfficiency.All(e => e <= 0)) return null;
        var best = (Error: double.MaxValue, Fit: (LearnedCurve?)null);
        for (var start = 0.30; start < 1.001; start += 0.05)
        {
            for (var days = 1.0; days <= 10; days += 0.5)
            {
                var curve = new LearningCurve(Math.Min(1, start), days);
                double top = 0, bottom = 0;
                for (var i = 0; i < dailyEfficiency.Count; i++)
                {
                    var share = curve.At(i + 1);
                    top += share * dailyEfficiency[i];
                    bottom += share * share;
                }
                var level = top / bottom;
                var error = dailyEfficiency.Select((e, i) => Math.Pow(e - level * curve.At(i + 1), 2)).Sum();
                if (error < best.Error - 1e-9) best = (error, new(curve, level));
            }
        }
        return best.Fit;
    }
}
