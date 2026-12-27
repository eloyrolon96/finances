using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Finances.IntegrationTests;

[Collection(PostgresCollection.Name)]
public class SecurityTests(Postgres postgres)
{
    private static readonly string[] PublicEndpoints =
    [
        "GET /openapi/{documentName}.json", "GET /", "GET /health/live", "GET /health/ready", "POST /sessions", "POST /users",
    ];

    [Fact]
    public async Task Only_the_listed_endpoints_are_public()
    {
        await using var api = new TestApi(await postgres.CreateMigratedDatabaseAsync());

        var publicEndpoints = api.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .SelectMany(endpoint => (endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                .Select(method => $"{method} /{endpoint.RoutePattern.RawText!.TrimStart('/')}"));

        Assert.Equal(PublicEndpoints.Order(), publicEndpoints.Order());
    }

    [Fact]
    public async Task An_endpoint_that_declares_no_access_requires_a_session()
    {
        await using var api = new TestApi(await postgres.CreateMigratedDatabaseAsync());
        var policies = api.Services.GetRequiredService<IAuthorizationPolicyProvider>();
        Assert.NotNull(await policies.GetFallbackPolicyAsync());

        using var response = await api.CreateClient().GetAsync("/any-path");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("/users", "post", "201", "400", "409")]
    [InlineData("/sessions", "post", "200", "400", "401", "429")]
    [InlineData("/sessions/current", "delete", "204", "401")]
    [InlineData("/users/me", "get", "200", "401")]
    [InlineData("/accounts", "get", "200", "401")]
    [InlineData("/accounts", "post", "201", "400", "401")]
    [InlineData("/accounts/{accountId}", "get", "200", "401", "404")]
    [InlineData("/accounts/{accountId}", "put", "200", "400", "401", "404")]
    [InlineData("/accounts/{accountId}", "delete", "204", "401", "404", "409")]
    [InlineData("/accounts/{accountId}/imports", "get", "200", "401", "404")]
    [InlineData("/accounts/{accountId}/imports", "post", "202", "400", "401", "404", "413")]
    [InlineData("/accounts/{accountId}/imports/{importId}", "get", "200", "401", "404")]
    [InlineData("/accounts/{accountId}/transactions", "get", "200", "400", "401", "404")]
    [InlineData("/accounts/{accountId}/transactions", "post", "201", "400", "401", "404")]
    [InlineData("/accounts/{accountId}/transactions/{transactionId}", "get", "200", "401", "404")]
    [InlineData("/accounts/{accountId}/transactions/{transactionId}", "put", "200", "400", "401", "404")]
    [InlineData("/accounts/{accountId}/transactions/{transactionId}", "delete", "204", "401", "404")]
    [InlineData("/accounts/{accountId}/transactions/{transactionId}/category", "put", "200", "400", "401", "404")]
    [InlineData("/alerts", "get", "200", "400", "401")]
    [InlineData("/alerts/{alertId}", "get", "200", "401", "404")]
    [InlineData("/alerts/{alertId}/dismissal", "put", "200", "401", "404")]
    [InlineData("/alerts/{alertId}/dismissal", "delete", "200", "401", "404")]
    [InlineData("/categories", "get", "200", "401")]
    [InlineData("/categories", "post", "201", "400", "401", "409")]
    [InlineData("/categories/{categoryId}", "get", "200", "401", "404")]
    [InlineData("/categories/{categoryId}", "put", "200", "400", "401", "404", "409")]
    [InlineData("/categories/{categoryId}", "delete", "204", "401", "404")]
    [InlineData("/reports/summary", "get", "200", "400", "401")]
    [InlineData("/reports/evolution", "get", "200", "400", "401")]
    [InlineData("/rules", "get", "200", "401")]
    [InlineData("/rules", "post", "201", "400", "401", "409")]
    [InlineData("/rules/{ruleId}", "get", "200", "401", "404")]
    [InlineData("/rules/{ruleId}", "put", "200", "400", "401", "404", "409")]
    [InlineData("/rules/{ruleId}", "delete", "204", "401", "404")]
    [InlineData("/rules/apply", "post", "200", "401")]
    public async Task The_documentation_describes_every_operation(string path, string method, params string[] statuses)
    {
        await using var api = new TestApi(await postgres.CreateMigratedDatabaseAsync());

        var document = await api.CreateClient().GetFromJsonAsync<JsonElement>("/openapi/v1.json");

        var operation = document.GetProperty("paths").GetProperty(path).GetProperty(method);
        Assert.False(string.IsNullOrWhiteSpace(operation.GetProperty("summary").GetString()));
        Assert.Equal(statuses, operation.GetProperty("responses").EnumerateObject().Select(response => response.Name).Order());
        Assert.Equal(!PublicEndpoints.Contains($"{method.ToUpperInvariant()} {path}"), operation.TryGetProperty("security", out _));
    }

    [Fact]
    public async Task The_documentation_explains_every_field_for_uploading_a_statement()
    {
        await using var api = new TestApi(await postgres.CreateMigratedDatabaseAsync());

        var document = await api.CreateClient().GetFromJsonAsync<JsonElement>("/openapi/v1.json");

        var operation = document.GetProperty("paths").GetProperty("/accounts/{accountId}/imports").GetProperty("post");
        var fields = operation.GetProperty("requestBody").GetProperty("content").GetProperty("multipart/form-data").GetProperty("schema")
            .GetProperty("allOf").EnumerateArray().SelectMany(part => part.GetProperty("properties").EnumerateObject()).ToList();
        Assert.Equal(11, fields.Count);
        Assert.All(fields, field => Assert.Contains($"`{field.Name}`: ", operation.GetProperty("description").GetString()));
    }

    [Theory]
    [InlineData("/reports/summary")]
    [InlineData("/reports/evolution")]
    public async Task The_documentation_says_which_report_parameters_are_required(string path)
    {
        await using var api = new TestApi(await postgres.CreateMigratedDatabaseAsync());

        var document = await api.CreateClient().GetFromJsonAsync<JsonElement>("/openapi/v1.json");

        var operation = document.GetProperty("paths").GetProperty(path).GetProperty("get");
        var required = operation.GetProperty("parameters").EnumerateArray()
            .Where(parameter => parameter.TryGetProperty("required", out var value) && value.GetBoolean())
            .Select(parameter => parameter.GetProperty("name").GetString());
        Assert.Equal(["from", "to"], required);
        Assert.Contains("income minus spending", operation.GetProperty("description").GetString());
    }

    [Fact]
    public async Task The_documentation_gives_the_type_and_sign_of_the_amount()
    {
        await using var api = new TestApi(await postgres.CreateMigratedDatabaseAsync());

        var document = await api.CreateClient().GetFromJsonAsync<JsonElement>("/openapi/v1.json");

        var schemas = document.GetProperty("components").GetProperty("schemas");
        var amount = Property("TransactionInput", "amount");
        Assert.Equal("number", amount.GetProperty("type").GetString());
        Assert.Equal("number", Property("TransactionResponse", "amount").GetProperty("type").GetString());
        Assert.Equal("decimal", Property("TransactionResponse", "amount").GetProperty("format").GetString());
        Assert.Equal("string", Property("TransactionInput", "date").GetProperty("type").GetString());
        Assert.Equal("string", Property("AccountInput", "type").GetProperty("type").GetString());
        Assert.Contains("card", Property("AccountInput", "type").GetProperty("description").GetString());
        Assert.Contains("Negative if the money goes out", amount.GetProperty("description").GetString());

        Assert.Equal("number", Property("NewTransactionInput", "amount").GetProperty("type").GetString());
        Assert.Equal("string", Property("NewTransactionInput", "date").GetProperty("type").GetString());
        Assert.Contains("YYYY-MM-DD", Property("NewTransactionInput", "date").GetProperty("description").GetString());
        foreach (var schema in new[] { "NewTransactionInput", "CategoryAssignment" })
        {
            Assert.Equal(["null", "string"], Property(schema, "categoryId").GetProperty("type").EnumerateArray().Select(type => type.GetString()).Order());
        }

        Assert.Equal("boolean", Property("CategoryInput", "excludedFromReports").GetProperty("type").GetString());
        Assert.DoesNotContain("excludedFromReports", schemas.GetProperty("CategoryInput").GetProperty("required").EnumerateArray().Select(name => name.GetString()));
        Assert.Equal("number", Property("SpendingSummary", "spending").GetProperty("type").GetString());
        Assert.Equal("uuid", Property("TransactionResponse", "categoryId").GetProperty("format").GetString());

        JsonElement Property(string schema, string name) =>
            schemas.GetProperty(schema).GetProperty("properties").GetProperty(name);
    }

    [Fact]
    public async Task Sensitive_data_is_not_readable_in_the_database_or_the_logs()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => api.RegisterAsync("alice@example.com")));
        await api.LogInAsync("alice@example.com", "another different password");
        var token = await api.GetTokenAsync("alice@example.com");
        using var client = api.ClientWith(token);
        (await client.GetAsync("/users/me")).EnsureSuccessStatusCode();

        var logs = string.Join('\n', api.Logs);
        var content = await DumpAsync(connectionString);

        Assert.Contains("/users/me", logs);
        Assert.Contains("alice@example.com", content);
        Assert.DoesNotContain("alice@example.com", logs);
        foreach (var secret in new[] { TestApi.Password, "another different password", token })
        {
            Assert.DoesNotContain(secret, logs);
            Assert.DoesNotContain(secret, content);
            // Binary columns are dumped in hexadecimal.
            Assert.DoesNotContain(Convert.ToHexStringLower(Encoding.UTF8.GetBytes(secret)), content);
        }
    }

    [Fact]
    public async Task Simultaneous_registrations_do_not_leave_the_email_in_the_database_logs()
    {
        // An email unique to this test: the server and its logs are shared with the others.
        const string email = "simultaneous-clash@example.com";
        await using var api = new TestApi(await postgres.CreateMigratedDatabaseAsync());

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => api.RegisterAsync(email)));

        Assert.DoesNotContain(email, await postgres.GetLogsAsync());
    }

    private static async Task<string> DumpAsync(string connectionString)
    {
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var tables = new List<string>();
        await using (var reader = await dataSource.CreateCommand("SELECT tablename FROM pg_tables WHERE schemaname = 'public'").ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                tables.Add(reader.GetString(0));
            }
        }

        var dump = new StringBuilder();
        foreach (var table in tables)
        {
            await using var reader = await dataSource.CreateCommand($"SELECT t::text FROM \"{table}\" t").ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                dump.AppendLine(reader.GetString(0));
            }
        }

        return dump.ToString();
    }
}
