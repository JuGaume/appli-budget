using System.Net;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using BudgetFoyer.Web;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

public class AccountPagesTests
{
    private static readonly YearMonth M = new(DateTime.Today.Year, DateTime.Today.Month);

    private static async Task SeedAsync(TestWebFactory f, Func<BudgetRepository, Task> seed)
    {
        using var scope = f.Services.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
        await repo.SeedCategoriesAsync();
        await seed(repo);
    }

    private static async Task<string> GetAsync(HttpClient c, string url) =>
        WebUtility.HtmlDecode(await (await c.GetAsync(url)).Content.ReadAsStringAsync());

    [Fact]
    public async Task CommonPage_ShowsContributionsAndClosing()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await SeedAsync(f, async r =>
        {
            await r.AddAsync(new Contribution { Member = Member.A, Month = M, Planned = 1000, Extra = 200 });
            await r.AddAsync(new Contribution { Member = Member.B, Month = M, Planned = 800 });
        });

        var html = await GetAsync(c, "/Comptes?account=Common&month=" + M);

        Assert.Contains("Compte commun</h1>", html);
        Assert.Contains("Contribution de Alice", html);
        Assert.Contains("Versement exceptionnel de Alice", html);
        Assert.Contains("Contribution de Bob", html);
        Assert.Contains("Solde en fin de mois", html);
        Assert.Contains(Fr.Money(2000m), html);
    }

    [Fact]
    public async Task PersonalPage_ShowsReimbursementLine()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await SeedAsync(f, async r =>
        {
            await r.AddAsync(new Contribution { Member = Member.A, Month = M, Planned = 1000 });
            await r.AddAsync(new Contribution { Member = Member.B, Month = M, Planned = 800 });
            await r.AddAsync(new ExceptionalExpense { Month = M, Label = "Courses", CategoryId = 1, Amount = 100, Account = Account.A, IsHousehold = true });
        });

        var a = await GetAsync(c, "/Comptes?account=A&month=" + M);
        Assert.Contains("Compte de Alice</h1>", a);
        Assert.Contains("Remboursement reçu de Bob", a);
        Assert.Contains("Courses", a);

        var b = await GetAsync(c, "/Comptes?account=B&month=" + M);
        Assert.Contains("Remboursement versé à Alice", b);
    }

    [Fact]
    public async Task AccountPage_BeforeStart_ShowsMessage()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = await GetAsync(c, "/Comptes?account=A&month=" + M);
        Assert.Contains("Pas encore de solde pour ce mois. Saisissez un solde de départ ci-dessous.", html);
    }

    [Fact]
    public async Task Opening_AcceptsNegative()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var r = await TestWebFactory.PostFormAsync(c, "/Comptes?account=A&handler=Opening",
            new() { ["OpeningMonth"] = M.ToString(), ["OpeningAmount"] = "-250,50" }, "/Comptes?account=A");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        using var scope = f.Services.CreateScope();
        var data = await scope.ServiceProvider.GetRequiredService<BudgetRepository>().LoadAsync();
        Assert.Equal(-250.50m, data.Openings!.Single(o => o.Account == Account.A).Balance);

        var html = await GetAsync(c, r.Headers.Location!.ToString());
        Assert.Contains("Solde en début de mois", html);
        Assert.Contains(Fr.Money(-250.50m), html);
    }

    [Fact]
    public async Task Opening_InvalidAmountRejected()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var r = await TestWebFactory.PostFormAsync(c, "/Comptes?account=A&handler=Opening",
            new() { ["OpeningMonth"] = M.ToString(), ["OpeningAmount"] = "abc" }, "/Comptes?account=A");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Le montant n'est pas valide.", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));

        using var scope = f.Services.CreateScope();
        var data = await scope.ServiceProvider.GetRequiredService<BudgetRepository>().LoadAsync();
        Assert.Empty(data.Openings!);
    }

    [Fact]
    public async Task Nav_ShowsAccountTabsWithNames()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = await GetAsync(c, "/");
        Assert.Contains("Compte commun", html);
        Assert.Contains("Compte de Alice", html);
        Assert.Contains("Compte de Bob", html);
    }

    [Fact]
    public async Task UnknownAccount_Returns404()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/Comptes?account=Z")).StatusCode);
    }

    [Fact]
    public async Task AccountPage_WithoutOpening_ShowsNoteUntilOpeningPosted()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await SeedAsync(f, r => r.AddAsync(new Contribution { Member = Member.A, Month = M, Planned = 1000 }));

        var html = await GetAsync(c, "/Comptes?account=Common&month=" + M);
        Assert.Contains("Solde calculé à partir de 0 depuis " + new DateTime(M.Year, M.Month, 1).ToString("MMMM yyyy", Fr.Culture) + " — saisissez un solde de départ pour un solde exact.", html);

        var r = await TestWebFactory.PostFormAsync(c, "/Comptes?account=Common&handler=Opening",
            new() { ["OpeningMonth"] = M.ToString(), ["OpeningAmount"] = "10" }, "/Comptes?account=Common");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        html = await GetAsync(c, "/Comptes?account=Common&month=" + M);
        Assert.DoesNotContain("Solde calculé à partir de 0", html);
    }

    [Fact]
    public async Task AccountPage_NotStarted_ShowsNoNote()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = await GetAsync(c, "/Comptes?account=A&month=" + M);
        Assert.DoesNotContain("Solde calculé à partir de 0", html);
    }

    private static string Plain(string html) =>
        System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(html, "<[^>]+>", " "), @"\s+", " ").Replace('\u202f', ' ').Replace('\u00a0', ' ');

    [Fact]
    public async Task CommonPage_IsExplained()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await SeedAsync(f, async r =>
        {
            await r.AddAsync(new Contribution { Member = Member.A, Month = M, Planned = 1000, Extra = 200 });
            await r.AddAsync(new Contribution { Member = Member.B, Month = M, Planned = 800 });
        });
        var text = Plain(await GetAsync(c, "/Comptes?account=Common&month=" + M));
        Assert.Contains("Le compte commun reçoit les contributions de Alice et Bob", text);
        Assert.Contains("Entrées (argent qui arrive sur le compte)", text);
        Assert.Contains("Sorties (argent qui quitte le compte)", text);
        Assert.Contains("Total des entrées " + Plain(Fr.Money(2000m)), text);
        Assert.Contains("Total des sorties", text);
        Assert.Contains("Aucune sortie ce mois-ci", text);
        Assert.Contains("le solde réel du compte au début d'un mois", text);
    }

    [Fact]
    public async Task PersonalPage_IsExplained()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await SeedAsync(f, r => r.AddAsync(new Contribution { Member = Member.A, Month = M, Planned = 1000 }));
        var text = Plain(await GetAsync(c, "/Comptes?account=A&month=" + M));
        Assert.Contains("Le compte de Alice reçoit ses revenus", text);
        Assert.Contains("sa contribution au compte commun", text);
    }

    [Fact]
    public async Task FutureMonth_SaysPlanned()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await SeedAsync(f, r => r.AddAsync(new Contribution { Member = Member.A, Month = M, Planned = 1000 }));
        Assert.Contains("Mois à venir", Plain(await GetAsync(c, "/Comptes?account=Common&month=" + M.AddMonths(2))));
        Assert.DoesNotContain("Mois à venir", Plain(await GetAsync(c, "/Comptes?account=Common&month=" + M)));
    }

    [Fact]
    public async Task AccountPage_HasTabsMonthLabelAndRedNegatives()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await SeedAsync(f, r => r.AddAsync(new RecurringExpense { Label = "Loyer", CategoryId = 1, Amount = 800, Start = M }));
        var html = await GetAsync(c, "/Comptes?account=A&month=" + M);
        var text = Plain(html);

        Assert.Contains("bf-tabs", html);
        Assert.Contains("href=\"/Comptes?account=Common&month=" + M + "\"", html);
        Assert.Contains("href=\"/Comptes?account=B&month=" + M + "\"", html);
        Assert.Contains("Commun · " + Plain(Fr.Money(-800m)), text);
        Assert.Contains(new DateTime(M.Year, M.Month, 1).ToString("MMMM yyyy", Fr.Culture), text);

        var common = await GetAsync(c, "/Comptes?account=Common&month=" + M);
        Assert.Matches("Solde en fin de mois : <strong class=\"bf-down\">", common);
    }

    [Fact]
    public async Task AccountPage_PanelNamesMonth_OpeningUsesMonthPicker()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/Comptes?account=A&month=2026-12"));
        Assert.Contains("Mouvements de décembre 2026", html);
        Assert.Matches("<input[^>]*id=\"OpeningMonth\"[^>]*type=\"month\"", html);
        Assert.DoesNotContain("AAAA-MM", html);
    }
}
