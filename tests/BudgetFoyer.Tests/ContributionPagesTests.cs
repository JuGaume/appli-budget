using System.Net;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

public class ContributionPagesTests
{
    private static async Task<BudgetData> LoadAsync(TestWebFactory f)
    {
        using var scope = f.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<BudgetRepository>().LoadAsync();
    }

    private static Dictionary<string, string> Form(string extraA = "", string extraB = "") => new()
    {
        ["PlannedA"] = "1000", ["ActualA"] = "", ["ExtraA"] = extraA,
        ["PlannedB"] = "800", ["ActualB"] = "", ["ExtraB"] = extraB,
    };

    [Fact]
    public async Task Extra_SavedPerMember()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var r = await TestWebFactory.PostFormAsync(c, "/Contributions?month=2026-03", Form(extraA: "150"));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var rows = (await LoadAsync(f)).Contributions.Where(x => x.Month == new YearMonth(2026, 3)).ToList();
        Assert.Equal(150m, rows.Single(x => x.Member == Member.A).Extra);
        Assert.Equal(0m, rows.Single(x => x.Member == Member.B).Extra);
    }

    [Fact]
    public async Task Extra_EmptyMeansZero()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await TestWebFactory.PostFormAsync(c, "/Contributions?month=2026-03", Form(extraA: "150"));
        var r = await TestWebFactory.PostFormAsync(c, "/Contributions?month=2026-03", Form());
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.All((await LoadAsync(f)).Contributions, x => Assert.Equal(0m, x.Extra));
    }

    [Fact]
    public async Task Extra_NegativeRejected()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var r = await TestWebFactory.PostFormAsync(c, "/Contributions?month=2026-03", Form(extraB: "-5"));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Le versement exceptionnel de Bob doit être un nombre positif ou nul.",
            WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
        Assert.Empty((await LoadAsync(f)).Contributions);
    }

    [Fact]
    public async Task Extra_NotPrefilledFromEarlierMonth()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await TestWebFactory.PostFormAsync(c, "/Contributions?month=2026-03", Form(extraA: "150"));
        var html = await (await c.GetAsync("/Contributions?month=2026-04")).Content.ReadAsStringAsync();
        Assert.Matches("name=\"ExtraA\"[^>]*value=\"\"|value=\"\"[^>]*name=\"ExtraA\"", html);
        var same = await (await c.GetAsync("/Contributions?month=2026-03")).Content.ReadAsStringAsync();
        Assert.Matches("name=\"ExtraA\"[^>]*value=\"150\"|value=\"150\"[^>]*name=\"ExtraA\"", same);
    }
}
