using Finances.Api;
using Finances.Domain;
using Finances.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Finances");
if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine("The environment variable ConnectionStrings__Finances is missing.");
    return 1;
}

builder.Services.AddDbContext<FinancesDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database", timeout: TimeSpan.FromSeconds(2));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<LoginAttemptGuard>();
builder.Services.AddScoped<ImportProcessor>();
builder.Services.AddSingleton<ImportWorker>();
builder.Services.AddHostedService(services => services.GetRequiredService<ImportWorker>());
builder.Services.AddScoped<AccountReviewer>();
builder.Services.AddSingleton<ReviewWorker>();
builder.Services.AddHostedService(services => services.GetRequiredService<ReviewWorker>());
builder.Services.AddSingleton<IPasswordHasher<Email>, PasswordHasher<Email>>();
builder.Services.Configure<PasswordHasherOptions>(options => options.IterationCount = 210_000);

builder.Services.AddAuthentication(SessionAuthentication.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, SessionAuthentication>(SessionAuthentication.SchemeName, null);
// Everything requires a session, except endpoints that declare AllowAnonymous.
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// Without a trace identifier, two equal errors produce the same body.
builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context => context.ProblemDetails.Extensions.Remove("traceId"));
builder.Services.AddApiDocumentation();

var app = builder.Build();

if (args is ["migrate"])
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<FinancesDbContext>().Database.MigrateAsync();
    return 0;
}

app.UseStatusCodePages();
app.UseWebInterface();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    // Statuses only: errors may include connection data.
    ResponseWriter = (http, report) => http.Response.WriteAsJsonAsync(
        report.Entries.ToDictionary(
            entry => entry.Key,
            entry => entry.Value.Status == HealthStatus.Healthy ? "healthy" : "unavailable")),
}).AllowAnonymous();
app.MapOpenApi().AllowAnonymous();
app.MapUsers();
app.MapSessions();
app.MapAccounts();
app.MapTransactions();
app.MapImports();
app.MapCategories();
app.MapRules();
app.MapReports();
app.MapAlerts();

app.Run();
return 0;
