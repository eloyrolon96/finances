using Finances.Infrastructure;

namespace Finances.Api;

/// <summary>Processes imports in the background. Pending ones are in the database: a restart does not lose them.</summary>
internal sealed partial class ImportWorker(IServiceScopeFactory scopes, ILogger<ImportWorker> logs) : BackgroundService
{
    // Finds the ones left from before a restart, those of another instance and those to be retried.
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim signal = new(0);

    /// <summary>Signals that there is a new import, to avoid waiting for the next check.</summary>
    public void Notify() => signal.Release();

    public override void Dispose()
    {
        signal.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<ImportProcessor>();
                while (await processor.ProcessNextAsync(stoppingToken))
                {
                }
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                // Only the type: the message may include data.
                ProcessingFailed(logs, error.GetType().Name);
            }

            await signal.WaitAsync(CheckInterval, stoppingToken);
        }
    }

    [LoggerMessage(LogLevel.Warning, "Imports could not be processed; retrying in a few seconds: {Type}.")]
    private static partial void ProcessingFailed(ILogger logs, string type);
}
