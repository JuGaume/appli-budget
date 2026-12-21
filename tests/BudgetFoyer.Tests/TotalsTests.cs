using System.Net;
using System.Text.RegularExpressions;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using BudgetFoyer.Web;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

public class TotalsTests
{
    private static readonly YearMonth Now = new(DateTime.Today.Year, DateTime.Today.Month);

    private static async Task SeedAsync(TestWebFactory f, Func<BudgetRepository, Task> seed)
    {
        using var scope = f.Services.CreateScope();
        await seed(scope.ServiceProvider.GetRequiredService<BudgetRepository>());
    }

    private static async Task<int> CategoryAsync(TestWebFactory f)
    {
        using var scope = f.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<BudgetRepository>().GetCategoriesAsync())[0].Id;
    }

    // Visible text of the <tfoot>, tags stripped, whitespace and non-breaking spaces normalised.
    private static string Foot(string html)
    {
        var m = Regex.Match(html, "<tfoot>(.*?)</tfoot>", RegexOptions.Singleline);
        Assert.True(m.Success, "no <tfoot>");
        return Plain(m.Groups[1].Value);
    }

    private static string Plain(string html) =>
        Regex.Replace(Regex.Replace(WebUtility.HtmlDecode(html), "<[^>]+>", " "), @"[\s  ]+", " ").Trim();

    private static string N(decimal amount) => Plain(Fr.Money(amount));

    private static async Task<string> GetAsync(HttpClient c, string url) => await (await c.GetAsync(url)).Content.ReadAsStringAsync();

    [Fact]
    public async Task Recurring_FooterTotalsCurrentItemsOfTheTab()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var cat = await CategoryAsync(f);
        await SeedAsync(f, async r =>
        {
            await r.AddAsync(new RecurringExpense { Label = "Loyer", CategoryId = cat, Amount = 1000, Start = Now });
            await r.AddAsync(new RecurringExpense { Label = "Sport", CategoryId = cat, Amount = 120, PeriodMonths = 12, Start = Now, Account = Account.A });
            await r.AddAsync(new RecurringExpense { Label = "Ancien", CategoryId = cat, Amount = 999, Start = Now.AddMonths(-24), End = Now.AddMonths(-12) });
        });

        Assert.Contains("Total mensuel " + N(1000m), Foot(await GetAsync(c, "/Recurring")));
        Assert.Contains("Total mensuel " + N(10m), Foot(await GetAsync(c, "/Recurring?account=A")));
        Assert.Contains(N(10m) + "/mois", Plain(await GetAsync(c, "/Recurring")));
    }

    [Fact]
    public async Task Incomes_FooterTotalsCurrentIncomes()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await SeedAsync(f, async r =>
        {
            await r.AddAsync(new Income { Member = Member.A, Label = "Salaire", MonthlyAmount = 2500, Start = Now });
            await r.AddAsync(new Income { Member = Member.B, Label = "Salaire", MonthlyAmount = 2078, Start = Now });
            await r.AddAsync(new Income { Member = Member.B, Label = "Prime finie", MonthlyAmount = 300, Start = Now.AddMonths(-6), End = Now.AddMonths(-1) });
        });

        Assert.Contains("Total mensuel " + N(2500m), Foot(await GetAsync(c, "/Incomes")));
        Assert.Contains("Total mensuel " + N(2078m), Foot(await GetAsync(c, "/Incomes?member=B")));
    }

    [Fact]
    public async Task Actuals_FooterTotalsPlannedAndEnteredReal()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var cat = await CategoryAsync(f);
        await SeedAsync(f, async r =>
        {
            await r.AddAsync(new RecurringExpense { Label = "Loyer", CategoryId = cat, Amount = 800, Start = Now });
            await r.AddAsync(new CategoryActual { CategoryId = cat, Month = Now, Amount = 750 });
        });

        var foot = Foot(await GetAsync(c, "/Actuals?month=" + Now));

        Assert.Contains("Total du mois " + N(800m) + " " + N(750m) + " − " + N(50m), foot);
    }

    [Fact]
    public async Task Forecast_FooterSumsIncomeExpensesAndNetOverTwelveMonths()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var cat = await CategoryAsync(f);
        await SeedAsync(f, async r =>
        {
            await r.AddAsync(new Income { Member = Member.A, Label = "Salaire", MonthlyAmount = 2000, Start = Now });
            await r.AddAsync(new RecurringExpense { Label = "Loyer", CategoryId = cat, Amount = 500, Start = Now });
        });

        var foot = Foot(await GetAsync(c, "/Forecast?from=" + Now));

        Assert.Contains("Total sur 12 mois " + N(24000m) + " " + N(6000m) + " " + N(18000m), foot);
    }

    [Fact]
    public async Task Contributions_ShowsAmountEachToCoverCommonExpenses_AndShortfall()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var cat = await CategoryAsync(f);
        await SeedAsync(f, async r =>
        {
            await r.AddAsync(new RecurringExpense { Label = "Loyer", CategoryId = cat, Amount = 1001, Start = Now });
            await r.AddAsync(new Contribution { Member = Member.A, Month = Now, Planned = 300 });
            await r.AddAsync(new Contribution { Member = Member.B, Month = Now, Planned = 300 });
        });

        var text = Plain(await GetAsync(c, "/Contributions?month=" + Now));

        Assert.Contains("Dépenses du compte commun " + N(1001m), text);
        Assert.Contains("Contributions " + N(600m), text);
        Assert.Contains("Pour les couvrir : " + N(500.50m) + " chacun", text);
        Assert.Contains("Il manque " + N(401m) + " par mois", text);
    }

    [Fact]
    public async Task Contributions_WhenCovered_SaysSo()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var cat = await CategoryAsync(f);
        await SeedAsync(f, async r =>
        {
            await r.AddAsync(new RecurringExpense { Label = "Loyer", CategoryId = cat, Amount = 1000, Start = Now });
            await r.AddAsync(new Contribution { Member = Member.A, Month = Now, Planned = 600 });
            await r.AddAsync(new Contribution { Member = Member.B, Month = Now, Planned = 500 });
        });

        var text = Plain(await GetAsync(c, "/Contributions?month=" + Now));

        Assert.Contains("Les contributions couvrent les dépenses du compte commun (+ " + N(100m) + ")", text);
    }

    [Fact]
    public async Task Contributions_FooterTotalsEachColumn()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await SeedAsync(f, async r =>
        {
            await r.AddAsync(new Contribution { Member = Member.A, Month = Now, Planned = 840, Actual = 900, Extra = 100 });
            await r.AddAsync(new Contribution { Member = Member.B, Month = Now, Planned = 840.5m });
        });

        var foot = Foot(await GetAsync(c, "/Contributions?month=" + Now));

        Assert.Equal("Total du mois " + N(1680.5m) + " " + N(900m) + " " + N(100m), foot);
    }

    [Fact]
    public async Task Contributions_FooterWithNothingEntered_ShowsDashes()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var foot = Foot(await GetAsync(c, "/Contributions?month=" + Now));

        Assert.Equal("Total du mois " + N(0m) + " — —", foot);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/Recurring")]
    [InlineData("/Exceptional")]
    [InlineData("/Incomes")]
    [InlineData("/Contributions")]
    [InlineData("/Actuals")]
    [InlineData("/Forecast")]
    [InlineData("/Categories")]
    public async Task Tables_AreSortable_AndScriptIsLoaded(string url)
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var cat = await CategoryAsync(f);
        await SeedAsync(f, async r =>
        {
            await r.AddAsync(new RecurringExpense { Label = "Loyer", CategoryId = cat, Amount = 800, Start = Now });
            await r.AddAsync(new ExceptionalExpense { Label = "Cadeau", CategoryId = cat, Amount = 30, Month = Now });
            await r.AddAsync(new Income { Member = Member.A, Label = "Salaire", MonthlyAmount = 2000, Start = Now });
        });

        var html = await GetAsync(c, url);

        Assert.Matches("<table class=\"[^\"]*\\bbf-sortable\\b", html);
        Assert.Contains("/js/site.js", html);
    }

    [Fact]
    public async Task Actuals_IsAboutTheCommonAccount_PlannedIncludesCommonExceptionalOnly()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var cat = await CategoryAsync(f);
        await SeedAsync(f, async r =>
        {
            await r.AddAsync(new RecurringExpense { Label = "Courses", CategoryId = cat, Amount = 600, Start = Now });
            await r.AddAsync(new ExceptionalExpense { Label = "Frigo", CategoryId = cat, Amount = 450, Month = Now });
            await r.AddAsync(new RecurringExpense { Label = "Perso", CategoryId = cat, Amount = 70, Start = Now, Account = Account.A });
            await r.AddAsync(new ExceptionalExpense { Label = "Perso foyer", CategoryId = cat, Amount = 30, Month = Now, Account = Account.B, IsHousehold = true });
        });

        var html = await GetAsync(c, "/Actuals?month=" + Now);
        var text = Plain(html);

        Assert.Contains("<h1 class=\"bf-page-title mb-3\">Totaux réels — compte commun</h1>", html);
        Assert.Contains("<title>Totaux réels — compte commun", WebUtility.HtmlDecode(html));
        Assert.Contains("Les comptes de Alice et de Bob ne sont pas concernés", text);
        Assert.Contains("Prévu sur le compte commun", text);
        Assert.Contains("Total du mois " + N(1050m), Foot(html));
    }

    [Fact]
    public async Task Contributions_IsAboutTheCommonAccount()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var html = await GetAsync(c, "/Contributions");
        var text = Plain(html);

        Assert.Contains("<h1 class=\"bf-page-title mb-3\">Contributions au compte commun</h1>", html);
        Assert.Contains("<title>Contributions au compte commun", WebUtility.HtmlDecode(html));
        Assert.Contains("versé chaque mois par Alice et Bob depuis leur compte vers le compte commun", text);
        Assert.Contains("l'écart est rééquilibré par un remboursement", text);
        Assert.Contains("n'entre pas dans le partage", text);
    }

    [Fact]
    public async Task Actuals_ShowsGapAndExplainsIt()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var cat = await CategoryAsync(f);
        await SeedAsync(f, async r =>
        {
            await r.AddAsync(new RecurringExpense { Label = "Loyer", CategoryId = cat, Amount = 800, Start = Now });
            await r.AddAsync(new CategoryActual { CategoryId = cat, Month = Now, Amount = 850 });
        });

        var html = await GetAsync(c, "/Actuals?month=" + Now);
        var text = Plain(html);

        Assert.Contains("Écart", text);
        Assert.Contains("+ " + N(50m), text);
        Assert.Contains("bf-down", html);
        Assert.Contains("en fin de mois", text);
        Assert.Contains("Un montant vide", text);
        Assert.Contains("Écart = réel − prévu", text);
        Assert.Contains("value=\"850\"", html);
        var tfoot = Regex.Match(html, "<tfoot>(.*?)</tfoot>", RegexOptions.Singleline).Groups[1].Value;
        Assert.Equal(3, Regex.Matches(tfoot, "<th class=\"text-end[^\"]*\">").Count);
    }

    [Fact]
    public async Task Actuals_ShowsMonthInFull()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await CategoryAsync(f);
        var text = Plain(WebUtility.HtmlDecode(await GetAsync(c, "/Actuals?month=2026-12")));
        Assert.Contains("Mois précédent", text);
        Assert.Contains("Dépenses réelles du compte commun en décembre 2026", text);
        Assert.DoesNotContain("2026-12", text);
    }

    [Fact]
    public async Task Contributions_FormCardNamesTheMonth()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var text = Plain(WebUtility.HtmlDecode(await GetAsync(c, "/Contributions?month=2026-12")));
        Assert.Contains("Compte commun — décembre 2026", text);
        Assert.Contains("Versements au compte commun en décembre 2026", text);
    }

    [Fact]
    public async Task Contributions_NavigationAndLabelsMatchOtherPages()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var html = WebUtility.HtmlDecode(await GetAsync(c, "/Contributions?month=" + Now));
        var text = Plain(html);

        Assert.Contains("Mois précédent", text);
        Assert.Contains("Mois suivant", text);
        Assert.Contains("/Contributions?month=" + Now.AddMonths(1), html);
        Assert.Contains("<th>Personne</th>", html);
        Assert.DoesNotContain(">Membre<", html);
        Assert.Contains("la dernière contribution prévue", text);
        Assert.DoesNotContain("Si le montant réel est vide", text);
    }
}
