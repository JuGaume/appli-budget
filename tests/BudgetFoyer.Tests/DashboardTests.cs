using System.Net;
using System.Text.RegularExpressions;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using BudgetFoyer.Web;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

public class DashboardTests
{
    private static YearMonth Today => new(DateTime.Today.Year, DateTime.Today.Month);

    private static string Normalize(string html) =>
        Regex.Replace(WebUtility.HtmlDecode(html).Replace(' ', ' ').Replace(' ', ' '), @"\s+", " ");

    private static string Plain(string html) => Regex.Replace(Regex.Replace(html, "<[^>]+>", " "), @"\s+", " ");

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
        Assert.Contains("Soldes des comptes en fin de mois", text);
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
            await repo.AddAsync(new Contribution { Member = Member.A, Month = Today, Planned = 1000m });
        }
        var text = Plain(await GetAsync(c, "/?month=" + Today));
        Assert.Contains("Compte commun " + Normalize(Fr.Money(1000m)) + " *", text);
        Assert.Contains("* Sans solde de départ : solde calculé à partir de 0 depuis le mois en cours.", text);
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
        Assert.Contains("* Sans solde de départ : solde calculé à partir de 0 depuis le mois en cours.", text);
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

    private static async Task SeedAsync(TestWebFactory f, Func<BudgetRepository, Task> seed)
    {
        using var scope = f.Services.CreateScope();
        await seed(scope.ServiceProvider.GetRequiredService<BudgetRepository>());
    }

    private static string Section(string html, string start, string end)
    {
        var i = html.IndexOf(start, StringComparison.Ordinal);
        Assert.True(i >= 0, start);
        var j = html.IndexOf(end, i, StringComparison.Ordinal);
        return j < 0 ? html[i..] : html[i..j];
    }

    [Fact]
    public async Task Home_ShowsCardsWithVariation()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var m = new YearMonth(DateTime.Today.Year, DateTime.Today.Month);
        await SeedAsync(f, async repo =>
        {
            await repo.AddAsync(new Contribution { Member = Member.A, Month = m, Planned = 1000m });
            await repo.AddAsync(new Contribution { Member = Member.B, Month = m, Planned = 1000m });
            await repo.AddAsync(new Income { Member = Member.A, Label = "Salaire", MonthlyAmount = 3000m, Start = m });
        });
        var text = await GetAsync(c, "/?month=" + m);
        var raw = Section(Section(text, "Soldes des comptes en fin de mois", "Aucune contribution"), "Compte de Alice", "Compte de Bob");
        var card = Plain(raw);
        Assert.Contains(Normalize("+ " + Fr.Money(2000m) + " ce mois"), card);
        Assert.Contains("bf-up", raw);
    }

    [Fact]
    public async Task Home_NotStartedAccount_ShowsDash()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var text = await GetAsync(c, "/?month=2026-11");
        var card = Section(Section(text, "Soldes des comptes en fin de mois", "Aucune contribution"), "Compte de Bob", "Aucune contribution");
        Assert.Contains("—", card);
        Assert.DoesNotContain("ce mois", card);
    }

    [Fact]
    public async Task Home_DonutMatchesHouseholdTotal()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var m = new YearMonth(2026, 11);
        await SeedAsync(f, async repo =>
        {
            var cats = await repo.GetCategoriesAsync();
            await repo.AddAsync(new CategoryActual { Month = m, CategoryId = cats[0].Id, Amount = 300m });
            await repo.AddAsync(new CategoryActual { Month = m, CategoryId = cats[1].Id, Amount = 100m });
        });
        var html = await (await c.GetAsync("/?month=2026-11")).Content.ReadAsStringAsync();
        Assert.Contains("role=\"img\"", html);
        var text = Normalize(html);
        Assert.Contains(Normalize(Fr.Money(300m)), text);
        Assert.Contains(Normalize(Fr.Money(100m)), text);
        Assert.Equal(2, Regex.Matches(html, "<circle[^>]*stroke-dasharray").Count);
        Assert.Matches("<text[^>]*>\\s*" + Regex.Escape(Normalize(Fr.Money(400m))) + "\\s*</text>", text);
    }

    [Fact]
    public async Task Home_NoExpense_ShowsEmptyMessage()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = await (await c.GetAsync("/?month=2026-11")).Content.ReadAsStringAsync();
        Assert.Contains("Aucune dépense ce mois-ci", html);
        Assert.DoesNotContain("<circle", html);
    }

    [Fact]
    public async Task Home_OnlyNegativeCategory_ListsItWithoutRing()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        string name = "";
        await SeedAsync(f, async repo =>
        {
            var cat = (await repo.GetCategoriesAsync())[0];
            name = cat.Name;
            await repo.AddAsync(new CategoryActual { Month = new YearMonth(2026, 11), CategoryId = cat.Id, Amount = -50m });
        });
        var html = await (await c.GetAsync("/?month=2026-11")).Content.ReadAsStringAsync();
        var text = Normalize(html);
        var card = Section(text, "Où part l'argent", "Le mois en bref");
        Assert.Contains(Normalize(name), card);
        Assert.Contains("Total du foyer :", card);
        Assert.DoesNotContain("<circle", html);
        Assert.DoesNotContain("Aucune dépense ce mois-ci", html);
    }

    [Fact]
    public async Task Home_MonthLinks_WorkWithAndWithoutHtmx()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = await (await c.GetAsync("/?month=2026-11")).Content.ReadAsStringAsync();
        Assert.Matches("href=\"/?\\?month=2026-10\"", html);
        Assert.Matches("hx-get=\"/?\\?month=2026-10\"", html);
        Assert.Contains("hx-target=\"#home-content\"", html);
        Assert.Contains("hx-push-url=\"true\"", html);
        Assert.Contains("id=\"home-prev\"", html);
        Assert.Contains("id=\"home-next\"", html);
        var req = new HttpRequestMessage(HttpMethod.Get, "/?month=2026-11");
        req.Headers.Add("HX-Request", "true");
        var r = await c.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("id=\"home-content\"", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Home_TitleAndMonthNavMatchOtherPages()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = System.Net.WebUtility.HtmlDecode(await (await c.GetAsync("/?month=2026-12")).Content.ReadAsStringAsync());
        Assert.Contains("<h1 class=\"bf-page-title mb-3\">Accueil</h1>", html);
        Assert.Contains("<strong>décembre 2026</strong>", html);
        Assert.Contains("Voir le détail par catégorie en décembre 2026", html);
        Assert.Matches("<details id=\"home-detail\" class=\"bf-card", html);
    }

    [Fact]
    public async Task Home_DetailTableInDetails()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        string name = "";
        await SeedAsync(f, async repo =>
        {
            var cat = (await repo.GetCategoriesAsync())[0];
            name = cat.Name;
            await repo.AddAsync(new CategoryActual { Month = new YearMonth(2026, 11), CategoryId = cat.Id, Amount = 120m });
        });
        var text = await GetAsync(c, "/?month=2026-11");
        Assert.Contains("<details", text);
        Assert.Contains("Voir le détail par catégorie", text);
        Assert.Contains("Perso (foyer)", text);
        var details = Section(text, "<details", "</details>");
        Assert.Contains(Normalize(name), details);
    }

    [Fact]
    public async Task Dashboard_IsExplained()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = await GetAsync(c, "/?month=" + Today);
        var text = Plain(html);
        Assert.Contains("<title>Accueil", html);
        Assert.Contains("Soldes des comptes en fin de mois", text);
        Assert.Contains("Remboursement entre vous", text);
        Assert.Contains("la moitié des contributions et des dépenses du foyer", text);
        Assert.Contains("Reste du mois", text);
        Assert.Contains("revenus − dépenses du foyer", text);
        Assert.Contains("compte commun + dépenses perso du foyer", text);
        foreach (var h in new[] { "Habituel (commun)", "Exceptionnel (commun)", "Réel (commun)", "Perso (foyer)" })
            Assert.Contains(h, text);
        Assert.Contains("Contributions au compte commun", text);
        Assert.Contains("Totaux réels (commun)", text);
    }

    [Fact]
    public async Task Dashboard_NavigationAndNegativesMatchOtherPages()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            await repo.SeedCategoriesAsync();
            var cat = (await repo.GetCategoriesAsync()).First().Id;
            await repo.AddAsync(new RecurringExpense { Label = "Loyer", CategoryId = cat, Amount = 800, Start = Today });
        }
        var html = await GetAsync(c, "/?month=" + Today);
        var text = Plain(html);
        Assert.Contains("« Mois précédent", text);
        Assert.Contains("Mois suivant »", text);
        Assert.Matches("font-size:30px;font-weight:700\" class=\"bf-down\"|class=\"bf-down\" style=\"font-size:30px", html);
        Assert.Matches("<th class=\"text-end bf-down\">[^<]*800", html);
    }
}
