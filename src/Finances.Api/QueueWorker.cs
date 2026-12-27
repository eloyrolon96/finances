namespace Finances.Api;

/// <summary>Does pending work in the background. It is in the database: a restart does not lose it.</summary>
internal abstract partial class QueueWorker(IServiceScopeFactory scopes, ILogger logs) : BackgroundService
{
    // Finds the work left from before a restart, that of another instance and what has to be retried.
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim signal = new(0);

    /// <summary>Signals that there is new work, to avoid waiting for the next check.</summary>
    public void Notify() => signal.Release();

    public override void Dispose()
    {
        signal.Dispose();
        base.Dispose();
    }

    /// <returns><c>false</c> if there was nothing pending.</returns>
    protected abstract Task<bool> DoNextAsync(IServiceProvider services, CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                while (await DoNextAsync(scope.ServiceProvider, stoppingToken))
                {
                }
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                // Only the type: the message may include data.
                WorkFailed(logs, GetType().Name, error.GetType().Name);
            }

            await signal.WaitAsync(CheckInterval, stoppingToken);
        }
    }

    [LoggerMessage(LogLevel.Warning, "{Worker} could not do its work; retrying in a few seconds: {Type}.")]
    private static partial void WorkFailed(ILogger logs, string worker, string type);
}
