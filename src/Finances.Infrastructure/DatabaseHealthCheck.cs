using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Finances.Infrastructure;

/// <summary>The database is healthy if it responds and has no pending migrations.</summary>
public sealed class DatabaseHealthCheck(IServiceScopeFactory scopes) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        // If the server stops responding, Npgsql can take a minute to complete the cancellation.
        // WaitAsync stops waiting when time runs out; the query ends later, in its own scope.
        var hasPending = await HasPendingMigrationsAsync(cancellationToken).WaitAsync(cancellationToken);

        return hasPending
            ? HealthCheckResult.Unhealthy("There are pending migrations.")
            : HealthCheckResult.Healthy();
    }

    private async Task<bool> HasPendingMigrationsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FinancesDbContext>();
        return (await db.Database.GetPendingMigrationsAsync(cancellationToken)).Any();
    }
}
