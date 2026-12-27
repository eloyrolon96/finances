using Microsoft.Extensions.FileProviders;
using Microsoft.Net.Http.Headers;

namespace Finances.Api;

/// <summary>
/// Serves the page of <c>web/</c>, already compiled, under <c>/app</c>: <c>/accounts</c> and others are of the API.
/// </summary>
internal static class WebInterface
{
    private const string Root = "/app";

    // Only its own files: whatever is in a description or in a statement, the browser does not execute or load it.
    private const string ContentPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self'; connect-src 'self'; "
        + "form-action 'self'; frame-ancestors 'none'; base-uri 'none'";

    public static void UseWebInterface(this WebApplication app)
    {
        var files = app.Environment.WebRootFileProvider;
        app.Map(Root, pages =>
        {
            pages.Use((http, next) =>
            {
                http.Response.Headers.ContentSecurityPolicy = ContentPolicy;
                http.Response.Headers.XContentTypeOptions = "nosniff";
                http.Response.Headers["Referrer-Policy"] = "no-referrer";
                return next(http);
            });
            pages.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = files,
                OnPrepareResponse = response => SetCache(response.Context),
            });
            pages.Run(http => SendPageAsync(http, files));
        });

        app.MapGet("/", () => TypedResults.Redirect(Root)).AllowAnonymous().ExcludeFromDescription();
    }

    /// <summary>All its addresses are the same file: which page to show is decided in the browser.</summary>
    private static async Task SendPageAsync(HttpContext http, IFileProvider files)
    {
        var page = files.GetFileInfo("index.html");
        if (!page.Exists || IsAsset(http) || !(HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method)))
        {
            http.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        SetCache(http);
        http.Response.ContentType = "text/html";
        http.Response.ContentLength = page.Length;
        if (HttpMethods.IsGet(http.Request.Method))
        {
            await http.Response.SendFileAsync(page, http.RequestAborted);
        }
    }

    /// <summary>The names of the assets change with their content; the rest is asked for again each time.</summary>
    private static void SetCache(HttpContext http) =>
        http.Response.Headers[HeaderNames.CacheControl] = IsAsset(http) ? "public, max-age=31536000, immutable" : "no-cache";

    private static bool IsAsset(HttpContext http) => http.Request.Path.StartsWithSegments("/assets");
}
