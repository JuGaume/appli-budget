namespace BudgetFoyer.Tests;

public class StackTests(TestWebFactory factory) : IClassFixture<TestWebFactory>
{
    [Fact]
    public async Task Layout_loads_htmx_and_bootstrap_without_jquery()
    {
        var client = await factory.CreateClientWithProfilesAsync();
        var html = await client.GetStringAsync("/");

        Assert.Contains("/lib/htmx/dist/htmx.min.js", html);
        Assert.Contains("/lib/bootstrap/dist/js/bootstrap.bundle.min.js", html);
        Assert.DoesNotContain("jquery", html, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("/lib/htmx/dist/htmx.min.js")]
    [InlineData("/lib/bootstrap/dist/js/bootstrap.bundle.min.js")]
    [InlineData("/lib/bootstrap/dist/css/bootstrap.min.css")]
    public async Task Front_end_libraries_are_served_locally(string path)
    {
        var client = factory.CreateClient();
        var response = await client.GetAsync(path);
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
    }
}
