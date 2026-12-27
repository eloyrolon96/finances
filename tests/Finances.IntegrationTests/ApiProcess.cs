using System.Diagnostics;

namespace Finances.IntegrationTests;

/// <summary>Runs the API as a separate process, as in production.</summary>
internal static class ApiProcess
{
    private const string ConnectionVariable = "ConnectionStrings__Finances";

    public static async Task<(int ExitCode, string Output)> RunAsync(string? connectionString, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("dotnet", [Path.Combine(AppContext.BaseDirectory, "Finances.Api.dll"), .. arguments])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = AppContext.BaseDirectory,
        };
        startInfo.Environment.Remove(ConnectionVariable);
        startInfo.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:0";
        if (connectionString is not null)
        {
            startInfo.Environment[ConnectionVariable] = connectionString;
        }

        using var process = Process.Start(startInfo)!;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
            var errors = process.StandardError.ReadToEndAsync(deadline.Token);
            await process.WaitForExitAsync(deadline.Token);
            return (process.ExitCode, await output + await errors);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("The API did not exit within 30 seconds.");
        }
    }
}
