using GarmentsFloor.Api.Services;

namespace GarmentsFloor.Api.Live;

public sealed partial class AlertWatch(AlertService alerts, FloorNews news, IConfiguration config, ILogger<AlertWatch> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, config.GetValue("Alerts:EverySeconds", 5))));
        do
        {
            // One bad round, such as a database that is restarting, must not end the watch for good.
            try { if (alerts.Check()) await news.Alerts(); }
            catch (Exception e) when (e is not OperationCanceledException) { Failed(log, e); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(LogLevel.Error, "Checking the alert rules failed. Trying again.")]
    private static partial void Failed(ILogger log, Exception error);
}
