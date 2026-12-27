using Finances.Infrastructure;

namespace Finances.Api;

/// <summary>Processes imports in the background.</summary>
internal sealed class ImportWorker(IServiceScopeFactory scopes, ReviewWorker reviews, ILogger<ImportWorker> logs)
    : QueueWorker(scopes, logs)
{
    private readonly HashSet<Guid> postponed = [];

    protected override async Task<bool> DoNextAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        if (!await services.GetRequiredService<ImportProcessor>().ProcessNextAsync(postponed, cancellationToken))
        {
            return false;
        }

        reviews.Notify();
        return true;
    }
}
