using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Finances.IntegrationTests;

/// <summary>The whole API in memory, with a simulated clock and captured logs.</summary>
public sealed class TestApi(string connectionString) : WebApplicationFactory<Program>
{
    public const string Password = "a nice long password";

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero));

    public ConcurrentQueue<string> Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Finances", connectionString);
        builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Clock)));
        builder.ConfigureLogging(logs => logs.SetMinimumLevel(LogLevel.Trace).AddProvider(new Capture(Logs)));
    }

    public Task<HttpResponseMessage> RegisterAsync(string? email, string? password = Password) =>
        CreateClient().PostAsJsonAsync("/users", new { email, password });

    public Task<HttpResponseMessage> LogInAsync(string? email, string? password = Password) =>
        CreateClient().PostAsJsonAsync("/sessions", new { email, password });

    public async Task<string> GetTokenAsync(string email)
    {
        using var response = await LogInAsync(email);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
    }

    public HttpClient ClientWith(string token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>Registers a person and returns a client logged in as them.</summary>
    public async Task<HttpClient> SignInAsAsync(string email)
    {
        using var registration = await RegisterAsync(email);
        registration.EnsureSuccessStatusCode();
        return ClientWith(await GetTokenAsync(email));
    }

    private sealed class Capture(ConcurrentQueue<string> logs) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            logs.Enqueue($"{formatter(state, exception)} {exception}");

        public void Dispose()
        {
        }
    }
}
