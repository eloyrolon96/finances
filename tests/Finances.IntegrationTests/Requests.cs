using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Finances.IntegrationTests;

/// <summary>Shortcuts for the account and transaction tests.</summary>
internal static class Requests
{
    public const string ValidTransaction = """{"date":"2027-01-15","amount":-12.34,"description":"Purchase"}""";

    /// <summary>Sends the JSON as is, so an amount arrives with the exact digits of the test.</summary>
    public static async Task<(HttpStatusCode Status, string Body)> SendAsync(
        this HttpClient client, string method, string path, string? json = null)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    public static Task<JsonElement> ReadAsync(this HttpClient client, string path) => client.GetFromJsonAsync<JsonElement>(path);

    /// <returns>The path of the created account.</returns>
    public static Task<string> CreateAccountAsync(this HttpClient client, string name = "Bank", string type = "bank", string currency = "EUR") =>
        CreateAsync(client, "/accounts", JsonSerializer.Serialize(new { name, type, currency }));

    /// <returns>The path of the created transaction.</returns>
    public static Task<string> CreateTransactionAsync(this HttpClient client, string account, string json = ValidTransaction) =>
        CreateAsync(client, $"{account}/transactions", json);

    /// <returns>The path of the created category.</returns>
    public static Task<string> CreateCategoryAsync(this HttpClient client, string name) =>
        CreateAsync(client, "/categories", JsonSerializer.Serialize(new { name }));

    /// <returns>The path of the created rule.</returns>
    public static Task<string> CreateRuleAsync(this HttpClient client, string text, string categoryId) =>
        CreateAsync(client, "/rules", Rule(text, categoryId));

    public static string Rule(string text, string categoryId) => JsonSerializer.Serialize(new { text, categoryId });

    /// <returns>The path of an own category, found by its name.</returns>
    public static async Task<string> CategoryAsync(this HttpClient client, string name) =>
        $"/categories/{await client.CategoryIdAsync(name)}";

    public static async Task<string> CategoryIdAsync(this HttpClient client, string name) =>
        (await client.ReadAsync("/categories")).EnumerateArray()
            .Single(category => category.GetProperty("name").GetString() == name).GetProperty("id").GetString()!;

    public static string[] FailedFields(string body) =>
        [.. JsonDocument.Parse(body).RootElement.GetProperty("errors").EnumerateObject().Select(field => field.Name)];

    private static async Task<string> CreateAsync(HttpClient client, string path, string json)
    {
        var (status, body) = await client.SendAsync("POST", path, json);
        Assert.True(status == HttpStatusCode.Created, $"{status}: {body}");
        return $"{path}/{JsonDocument.Parse(body).RootElement.GetProperty("id").GetString()}";
    }
}
