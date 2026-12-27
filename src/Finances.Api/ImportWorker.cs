using Finances.Infrastructure;

namespace Finances.Api;

/// <summary>Processes imports in the background.</summary>
internal sealed class ImportWorker(IServiceScopeFactory scopes, ReviewWorker reviews, ILogger<ImportWorker> logs)
    : QueueWorker(scopes, logs)
{
    protected override async Task<bool> DoNextAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        if (!await services.GetRequiredService<ImportProcessor>().ProcessNextAsync(cancellationToken))
        {
            return false;
        }

        reviews.Notify();
        return true;
    }
}
