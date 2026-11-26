namespace BudgetFoyer.Tests;

public class HealthTests : IClassFixture<TestWebFactory>
{
    private readonly TestWebFactory _factory;

    public HealthTests(TestWebFactory factory) => _factory = factory;

    [Fact]
    public async Task Health_returns_ok()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ok", await response.Content.ReadAsStringAsync());
    }
}
