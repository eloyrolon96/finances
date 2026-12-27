namespace Finances.IntegrationTests;

public class ConfigurationTests
{
    [Fact]
    public async Task Without_a_connection_string_the_api_exits_and_names_the_variable()
    {
        var (exitCode, output) = await ApiProcess.RunAsync(connectionString: null);

        Assert.NotEqual(0, exitCode);
        Assert.Contains("ConnectionStrings__Finances", output);
    }
}
