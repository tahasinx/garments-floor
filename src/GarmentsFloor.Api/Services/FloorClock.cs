namespace GarmentsFloor.Api.Services;

/// <summary>The time on the factory wall. Kept apart from the server's clock so a demo or a test can choose the hour.</summary>
public interface IFloorClock
{
    DateTimeOffset Now { get; }
}

public static class FactoryTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(6);

    public static DateTimeOffset On(DateOnly day, TimeOnly time) => new(day.ToDateTime(time), Offset);
    public static DateOnly Day(this DateTimeOffset at) => DateOnly.FromDateTime(at.ToOffset(Offset).DateTime);
    public static TimeOnly Time(this DateTimeOffset at) => TimeOnly.FromDateTime(at.ToOffset(Offset).DateTime);
}

public sealed class WallClock : IFloorClock
{
    public DateTimeOffset Now => DateTimeOffset.UtcNow.ToOffset(FactoryTime.Offset);
}

/// <summary>Starts in the middle of a working day and runs faster than real time until the shift ends.</summary>
public sealed class DemoClock(DateTimeOffset start, DateTimeOffset end, double speed) : IFloorClock
{
    private readonly long _started = Environment.TickCount64;

    public DateTimeOffset Now
    {
        get
        {
            var now = start.AddMilliseconds((Environment.TickCount64 - _started) * speed);
            return now < end ? now : end;
        }
    }
}
