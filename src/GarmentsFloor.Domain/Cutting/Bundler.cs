namespace GarmentsFloor.Domain.Cutting;

/// <summary>Plies spread from one fabric roll, from the bottom of the lay upwards.</summary>
public sealed record RollInLay(string RollNumber, string Shade, int Plies);

public sealed record Bundle(int Number, string Size, string Shade, string RollNumber, int FirstPly, int LastPly)
{
    public int Pieces => LastPly - FirstPly + 1;
}

public static class Bundler
{
    /// <summary>
    /// Ties the cut parts of a lay into bundles. A bundle never crosses from one roll to the next, because two
    /// rolls of the same colour can differ slightly and a sleeve must match its body.
    /// </summary>
    public static IReadOnlyList<Bundle> Tie(Lay lay, IReadOnlyList<RollInLay> rolls, int maxPieces, int firstNumber = 1)
    {
        if (maxPieces < 1) throw new RuleException("bundle.size");
        if (rolls.Any(r => r.Plies < 1)) throw new RuleException("bundle.emptyRoll");
        var spread = rolls.Sum(r => r.Plies);
        if (spread != lay.Plies) throw new RuleException("bundle.plies", lay.Plies, spread);

        var bundles = new List<Bundle>();
        foreach (var (size, copies) in lay.Marker)
        {
            for (var copy = 0; copy < copies; copy++)
            {
                var ply = 1;
                foreach (var roll in rolls)
                {
                    foreach (var pieces in Split(roll.Plies, maxPieces))
                    {
                        bundles.Add(new(firstNumber + bundles.Count, size, roll.Shade, roll.RollNumber, ply, ply + pieces - 1));
                        ply += pieces;
                    }
                }
            }
        }
        return bundles;
    }

    /// <summary>Shares plies out evenly, so 41 plies in bundles of 20 become 14, 14 and 13 rather than 20, 20 and 1.</summary>
    private static IEnumerable<int> Split(int plies, int max)
    {
        var count = (plies + max - 1) / max;
        for (var i = 0; i < count; i++) yield return plies / count + (i < plies % count ? 1 : 0);
    }
}
