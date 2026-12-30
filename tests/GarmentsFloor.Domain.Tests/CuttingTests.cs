using GarmentsFloor.Domain;
using GarmentsFloor.Domain.Cutting;
using Xunit;

namespace GarmentsFloor.Tests;

public sealed class CuttingTests
{
    [Fact]
    public void A_balanced_order_is_cut_in_one_lay()
    {
        var lays = CutPlanner.Plan([new("S", 100), new("M", 200), new("L", 200), new("XL", 100)], 100, 6);
        Assert.Equal(1, lays.Count);
        Assert.Equal(new[] { 1, 2, 2, 1 }, lays[0].Marker.Select(m => m.Pieces));
    }

    [Fact]
    public void Random_orders_are_cut_exactly_and_within_the_table_limits()
    {
        var random = new Random(7);
        for (var run = 0; run < 400; run++)
        {
            SizeQuantity[] order = [.. new[] { "XS", "S", "M", "L", "XL" }.Select(s => new SizeQuantity(s, random.Next(0, 900)))];
            int plies = random.Next(1, 121), garments = random.Next(1, 9);
            var lays = CutPlanner.Plan(order, plies, garments);
            foreach (var o in order) Assert.Equal(o.Pieces, lays.Sum(l => l.Plies * l.Marker.Where(m => m.Size == o.Size).Sum(m => m.Pieces)));
            Assert.True(lays.All(l => l.Plies <= plies && l.Marker.Sum(m => m.Pieces) <= garments));
        }
    }

    [Fact]
    public void Bundles_never_mix_rolls_and_cover_every_ply_once()
    {
        var lay = new Lay(1, 61, [new("M", 2), new("L", 1)]);
        var bundles = Bundler.Tie(lay, [new("R1", "A", 41), new("R2", "B", 20)], 20, 101);
        Assert.Equal(new[] { 14, 14, 13, 20 }, bundles.Take(4).Select(b => b.Pieces));
        Assert.Equal(new[] { "A", "A", "A", "B" }, bundles.Take(4).Select(b => b.Shade));
        Assert.Equal(lay.Pieces, bundles.Sum(b => b.Pieces));
        Assert.Equal(Enumerable.Range(101, 12), bundles.Select(b => b.Number));
        Assert.Equal(61, bundles[3].LastPly);
    }

    [Fact]
    public void Spreading_the_wrong_number_of_plies_is_refused() =>
        Assert.Equal("bundle.plies", Assert.Throws<RuleException>(() => Bundler.Tie(new(1, 50, [new("M", 1)]), [new("R1", "A", 49)], 20)).Code);
}
