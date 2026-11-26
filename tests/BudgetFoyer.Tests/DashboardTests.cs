using System.Net;
using System.Text.RegularExpressions;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

public class DashboardTests
{
    private static string Normalize(string html) =>
        Regex.Replace(WebUtility.HtmlDecode(html).Replace(' ', ' ').Replace(' ', ' '), @"\s+", " ");

    private static async Task<string> GetAsync(HttpClient c, string url)
    {
        var r = await c.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return Normalize(await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Empty_database_shows_balanced_accounts_and_zero_totals()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateAuthenticatedClientAsync();
        var text = await GetAsync(c, "/?month=2026-11");
        Assert.Contains("Comptes équilibrés", text);
        Assert.Contains("0,00 €", text);
        Assert.Contains("Revenus", text);
        Assert.Contains("Solde", text);
    }

    [Fact]
    public async Task Known_contributions_produce_settlement_sentence_with_display_names()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateAuthenticatedClientAsync();
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            await repo.AddAsync(new Contribution { Member = Member.A, Month = new YearMonth(2026, 11), Planned = 1200m });
            await repo.AddAsync(new Contribution { Member = Member.B, Month = new YearMonth(2026, 11), Planned = 200m });
        }
        var text = await GetAsync(c, "/?month=2026-11");
        Assert.Contains("Bob doit 500,00 € à Alice", text);
        Assert.DoesNotContain("Comptes équilibrés", text);
    }

    [Fact]
    public async Task Invalid_month_falls_back_to_current_month()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateAuthenticatedClientAsync();
        var text = await GetAsync(c, "/?month=2026-13");
        Assert.Contains(new YearMonth(DateTime.Today.Year, DateTime.Today.Month).ToString(), text);
    }

    [Fact]
    public async Task Forecast_lists_twelve_months()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateAuthenticatedClientAsync();
        var html = await (await c.GetAsync("/Forecast?from=2026-11")).Content.ReadAsStringAsync();
        Assert.Equal(12, Regex.Matches(html, "<tr data-month=").Count);
        Assert.Contains("2026-11", html);
        Assert.Contains("2027-10", html);
    }

    [Fact]
    public async Task Privacy_page_is_gone()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateAuthenticatedClientAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/Privacy")).StatusCode);
    }
}
