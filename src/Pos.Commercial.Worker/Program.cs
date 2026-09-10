var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHostedService<Worker>();
await builder.Build().RunAsync();

public sealed class Worker(ILogger<Worker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Commercial worker started; no jobs are enabled in Story 1.1.");
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
