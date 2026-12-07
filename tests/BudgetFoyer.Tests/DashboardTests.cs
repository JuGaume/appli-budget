using System.Net;
using System.Text.RegularExpressions;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using BudgetFoyer.Web;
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
    public async Task Empty_database_shows_no_contribution_message_and_zero_totals()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var text = await GetAsync(c, "/?month=2026-11");
        Assert.Contains("Aucune contribution saisie pour ce mois", text);
        Assert.DoesNotContain("Comptes équilibrés", text);
        Assert.Contains("0,00 €", text);
        Assert.Contains("Revenus", text);
        Assert.Contains("Solde", text);
    }

    [Fact]
    public async Task Known_contributions_produce_settlement_sentence_with_display_names()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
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
        var c = await f.CreateClientWithProfilesAsync();
        var text = await GetAsync(c, "/?month=2026-13");
        Assert.Contains(new YearMonth(DateTime.Today.Year, DateTime.Today.Month).ToString(), text);
    }

    [Fact]
    public async Task Forecast_lists_twelve_months()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = await (await c.GetAsync("/Forecast?from=2026-11")).Content.ReadAsStringAsync();
        Assert.Equal(12, Regex.Matches(html, "<tr data-month=").Count);
        Assert.Contains("2026-11", html);
        Assert.Contains("2027-10", html);
    }

    [Fact]
    public async Task Privacy_page_is_gone()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/Privacy")).StatusCode);
    }

    [Fact]
    public async Task Equal_contributions_show_balanced_accounts()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            await repo.AddAsync(new Contribution { Member = Member.A, Month = new YearMonth(2026, 11), Planned = 500m });
            await repo.AddAsync(new Contribution { Member = Member.B, Month = new YearMonth(2026, 11), Planned = 500m });
        }
        var text = await GetAsync(c, "/?month=2026-11");
        Assert.Contains("Comptes équilibrés", text);
    }

    [Fact]
    public async Task Line_with_actual_shows_hint_that_actual_replaces_planned()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var without = await GetAsync(c, "/?month=2026-11");
        Assert.DoesNotContain("réel saisi", without);
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            var cat = (await repo.GetCategoriesAsync())[0];
            await repo.AddAsync(new CategoryActual { Month = new YearMonth(2026, 11), CategoryId = cat.Id, Amount = 300m });
        }
        var text = await GetAsync(c, "/?month=2026-11");
        Assert.Contains("réel saisi : remplace prévu + exceptionnel", text);
    }

    [Fact]
    public async Task Dashboard_SettlementCountsHouseholdExpense()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            var cat = (await repo.GetCategoriesAsync())[0];
            await repo.AddAsync(new Contribution { Member = Member.A, Month = new YearMonth(2026, 11), Planned = 500m });
            await repo.AddAsync(new Contribution { Member = Member.B, Month = new YearMonth(2026, 11), Planned = 500m });
            await repo.AddAsync(new ExceptionalExpense { Month = new YearMonth(2026, 11), Label = "x", CategoryId = cat.Id, Amount = 100m, Account = Account.A, IsHousehold = true });
        }
        var text = await GetAsync(c, "/?month=2026-11");
        Assert.Contains("Bob doit 50,00 € à Alice", text);
        Assert.Contains("Perso (foyer)", text);
    }

    [Fact]
    public async Task Dashboard_NoContributionButHouseholdExpense_ShowsSettlement()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            var cat = (await repo.GetCategoriesAsync())[0];
            await repo.AddAsync(new ExceptionalExpense { Month = new YearMonth(2026, 11), Label = "x", CategoryId = cat.Id, Amount = 100m, Account = Account.A, IsHousehold = true });
        }
        var text = await GetAsync(c, "/?month=2026-11");
        Assert.DoesNotContain("Aucune contribution saisie", text);
        Assert.Contains("Bob doit 50,00 € à Alice", text);
    }

    [Fact]
    public async Task Dashboard_ShowsThreeClosingBalances()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var text = await GetAsync(c, "/?month=2026-11");
        Assert.Contains("Soldes de fin de mois", text);
        Assert.Contains("Compte commun", text);
        Assert.Contains("Compte de Alice", text);
        Assert.Contains("Compte de Bob", text);
        var html = await (await c.GetAsync("/?month=2026-11")).Content.ReadAsStringAsync();
        Assert.Contains("/Comptes?account=Common&amp;month=2026-11", html);
        Assert.Contains("/Comptes?account=A&amp;month=2026-11", html);
    }

    [Fact]
    public async Task Dashboard_WithoutOpenings_ShowsStarsAndFootnote()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            await repo.AddAsync(new Contribution { Member = Member.A, Month = new YearMonth(2026, 11), Planned = 1000m });
        }
        var text = await GetAsync(c, "/?month=2026-11");
        Assert.Contains("Compte commun</a> : " + Normalize(Fr.Money(1000m)) + " *", text);
        Assert.Contains("* Sans solde de départ : calculé à partir de 0.", text);
    }

    [Fact]
    public async Task Dashboard_WithOpeningsEverywhere_HasNoFootnote()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            foreach (var a in new[] { Account.Common, Account.A, Account.B })
                await repo.SetOpeningAsync(a, new YearMonth(2026, 11), 0m);
        }
        var text = await GetAsync(c, "/?month=2026-11");
        Assert.DoesNotContain("Sans solde de départ", text);
    }

    [Fact]
    public async Task Forecast_WithoutOpenings_ShowsFootnote()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            await repo.AddAsync(new Contribution { Member = Member.A, Month = new YearMonth(2026, 11), Planned = 1000m });
        }
        var text = await GetAsync(c, "/Forecast?from=2026-11");
        Assert.Contains(Normalize(Fr.Money(1000m)) + " *", text);
        Assert.Contains("* Sans solde de départ : calculé à partir de 0.", text);
    }

    [Fact]
    public async Task Dashboard_FutureMonth_ShowsForecastSettlementNotMissingMessage()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            await repo.AddAsync(new Contribution { Member = Member.A, Month = new YearMonth(2026, 11), Planned = 1200m });
            await repo.AddAsync(new Contribution { Member = Member.B, Month = new YearMonth(2026, 11), Planned = 1000m });
        }
        var next = new YearMonth(DateTime.Today.Year, DateTime.Today.Month).AddMonths(3);
        var text = await GetAsync(c, "/?month=" + next);
        Assert.DoesNotContain("Aucune contribution saisie", text);
        Assert.Contains("Bob doit 100,00 € à Alice (prévisionnel)", text);
    }
}
