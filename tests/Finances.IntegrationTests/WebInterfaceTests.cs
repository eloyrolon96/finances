using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Finances.IntegrationTests;

/// <summary>How the API serves the page. The page itself is tested in <c>web/</c>.</summary>
public sealed class WebInterfaceTests : IDisposable
{
    private const string Page = "<!doctype html><title>the page</title>";

    // The database is not used: the page must open even if it does not respond.
    private readonly TestApi api = new("Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none");
    private readonly DirectoryInfo files = Directory.CreateTempSubdirectory("finances-web");
    private readonly HttpClient client;

    public WebInterfaceTests()
    {
        files.CreateSubdirectory("assets");
        File.WriteAllText(Path.Combine(files.FullName, "index.html"), Page);
        File.WriteAllText(Path.Combine(files.FullName, "assets", "main-1a2b.js"), "code");
        client = api.WithWebHostBuilder(host => host.UseWebRoot(files.FullName))
            .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    [Fact]
    public async Task The_root_leads_to_the_page()
    {
        using var response = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/app", response.Headers.Location?.ToString());
    }

    [Theory]
    [InlineData("/app")]
    [InlineData("/app/")]
    [InlineData("/app/index.html")]
    [InlineData("/app/accounts")]
    [InlineData("/app/transactions?account=1&from=2027-01-01")]
    [InlineData("/app/does/not.exist")]
    public async Task Every_address_of_the_page_returns_it_without_a_session(string address)
    {
        using var response = await client.GetAsync(address);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Page, await response.Content.ReadAsStringAsync());
        // Otherwise the browser could keep asking for files of a previous version.
        Assert.True(response.Headers.CacheControl?.NoCache);
    }

    [Theory]
    [InlineData("/app/accounts")]
    [InlineData("/app/assets/main-1a2b.js")]
    public async Task The_page_can_only_use_its_own_files(string address)
    {
        using var response = await client.GetAsync(address);

        var policy = Assert.Single(response.Headers.GetValues("Content-Security-Policy")).Split("; ");
        Assert.Contains("default-src 'none'", policy);
        Assert.Contains("script-src 'self'", policy);
        Assert.Contains("connect-src 'self'", policy);
        Assert.Contains("frame-ancestors 'none'", policy);
        Assert.DoesNotContain(policy, rule => rule.Contains("unsafe") || rule.Contains("http") || rule.Contains('*'));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
    }

    [Fact]
    public async Task Its_files_are_kept_by_the_browser_and_the_missing_ones_are_not_the_page()
    {
        using var file = await client.GetAsync("/app/assets/main-1a2b.js");
        using var missing = await client.GetAsync("/app/assets/main-0000.js");

        Assert.Equal("code", await file.Content.ReadAsStringAsync());
        Assert.Equal("text/javascript", file.Content.Headers.ContentType?.MediaType);
        Assert.Equal(TimeSpan.FromDays(365), file.Headers.CacheControl?.MaxAge);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Theory]
    [InlineData("/accounts")]
    [InlineData("/alerts")]
    [InlineData("/application")]
    [InlineData("/index.html")]
    public async Task The_addresses_of_the_api_still_require_a_session(string address)
    {
        using var response = await client.GetAsync(address);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(response.Headers.Contains("Content-Security-Policy"));
    }

    [Fact]
    public async Task Without_the_files_the_api_works_and_the_page_does_not_exist()
    {
        using var alone = api.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await alone.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await alone.GetAsync("/app")).StatusCode);
    }

    public void Dispose()
    {
        client.Dispose();
        api.Dispose();
        files.Delete(recursive: true);
    }
}
