namespace GarmentsFloor.Domain.Orders;

public enum ShipmentRisk { OnTime, Tight, Late, Stalled }

public sealed record Forecast(DateOnly? ReadyOn, ShipmentRisk Risk);

public sealed record FactoryCalendar(DayOfWeek WeeklyHoliday, IReadOnlySet<DateOnly> Holidays)
{
    public bool IsWorkday(DateOnly day) => day.DayOfWeek != WeeklyHoliday && !Holidays.Contains(day);
}

public static class ShipmentForecast
{
    private const int TwoYears = 730;

    /// <summary>
    /// Projects the day the last piece is packed from recent daily output. Today counts as over, so a forecast
    /// made in the evening is right and one made in the morning is a day on the safe side.
    /// </summary>
    public static Forecast Project(int piecesLeft, IReadOnlyList<int> recentDailyOutput, DateOnly today, DateOnly shipOn, FactoryCalendar calendar, int bufferDays = 2)
    {
        if (piecesLeft <= 0) return new(today, today <= shipOn ? ShipmentRisk.OnTime : ShipmentRisk.Late);
        var output = recentDailyOutput.Sum();
        if (output <= 0) return new(null, ShipmentRisk.Stalled);

        // Whole days needed at the average rate, kept in integers: left ÷ (output ÷ days), rounded up.
        var days = ((long)piecesLeft * recentDailyOutput.Count + output - 1) / output;
        var day = today;
        for (var guard = 0; days > 0; guard++)
        {
            if (guard > TwoYears) return new(null, ShipmentRisk.Stalled);
            day = day.AddDays(1);
            if (calendar.IsWorkday(day)) days--;
        }
        var risk = day > shipOn ? ShipmentRisk.Late : day.AddDays(bufferDays) > shipOn ? ShipmentRisk.Tight : ShipmentRisk.OnTime;
        return new(day, risk);
    }
}
