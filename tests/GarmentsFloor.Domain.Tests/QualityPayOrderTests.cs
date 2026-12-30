using GarmentsFloor.Domain;
using GarmentsFloor.Domain.Orders;
using GarmentsFloor.Domain.Pay;
using GarmentsFloor.Domain.Quality;
using Xunit;

namespace GarmentsFloor.Tests;

public sealed class QualityPayOrderTests
{
    // Values read from the published table, not computed.
    [Theory]
    [InlineData(1_000, 2.5, 'J', 80, 5)]
    [InlineData(1_000, 4.0, 'J', 80, 7)]
    [InlineData(3_000, 2.5, 'K', 125, 7)]
    [InlineData(5_000, 2.5, 'L', 200, 10)]
    [InlineData(5_000, 1.5, 'L', 200, 7)]
    [InlineData(20_000, 4.0, 'M', 315, 21)]
    [InlineData(200_000, 2.5, 'N', 500, 21)]
    [InlineData(40, 2.5, 'C', 5, 0)]
    [InlineData(80, 2.5, 'F', 20, 1)]
    [InlineData(10, 1.0, 'E', 10, 0)]
    public void Sampling_plans_match_the_standard(int lot, decimal aql, char letter, int sample, int accept) =>
        Assert.Equal(new SamplingPlan(letter, sample, accept), Aql.PlanFor(lot, aql));

    [Fact]
    public void Pay_is_rounded_once_and_topped_up_to_the_guarantee()
    {
        var scans = Enumerable.Repeat(new PieceWork("Hem", 5, 100), 12);
        Assert.Equal(500L, PieceRatePay.Calculate(scans, 0, 26, 26).Earned);
        var pay = PieceRatePay.Calculate([new("Hem", 1_200, 5_000)], 1_300_000, 13, 26);
        Assert.Equal(new PayResult(500_000, 650_000), pay);
        Assert.Equal(150_000L, pay.TopUp);
        Assert.Equal("pay.days", Assert.Throws<RuleException>(() => PieceRatePay.Calculate([], 0, 27, 26)).Code);
    }

    [Fact]
    public void Forecast_skips_holidays_and_warns_in_time()
    {
        var thursday = new DateOnly(2026, 12, 31);
        var calendar = new FactoryCalendar(DayOfWeek.Friday, new HashSet<DateOnly> { new(2027, 1, 3) });
        Forecast At(int left, int shipIn) => ShipmentForecast.Project(left, [900, 1_100, 1_000], thursday, thursday.AddDays(shipIn), calendar);
        Assert.Equal(new Forecast(new DateOnly(2027, 1, 4), ShipmentRisk.OnTime), At(2_000, 6));
        Assert.Equal(ShipmentRisk.Tight, At(2_000, 5).Risk);
        Assert.Equal(ShipmentRisk.Late, At(2_001, 4).Risk);
        Assert.Null(ShipmentForecast.Project(5, [0, 0], thursday, thursday, calendar).ReadyOn);
    }
}
