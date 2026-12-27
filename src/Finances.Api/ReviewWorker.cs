using Finances.Infrastructure;

namespace Finances.Api;

/// <summary>Looks for anomalies in the background, in the accounts whose transactions changed.</summary>
internal sealed class ReviewWorker(IServiceScopeFactory scopes, ILogger<ReviewWorker> logs) : QueueWorker(scopes, logs)
{
    protected override Task<bool> DoNextAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<AccountReviewer>().ReviewNextAsync(cancellationToken);
}
