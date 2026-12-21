using System.Net;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

/// <summary>Après chaque enregistrement, la page suivante confirme ce qui a été fait, une seule fois.</summary>
public class FlashTests
{
    private static async Task<string> PostThenFollowAsync(HttpClient c, string url, Dictionary<string, string> fields, string? tokenPage = null)
    {
        var r = await TestWebFactory.PostFormAsync(c, url, fields, tokenPage);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        return WebUtility.HtmlDecode(await c.GetStringAsync(r.Headers.Location!.OriginalString));
    }

    private static async Task<int> CategoryAsync(TestWebFactory f)
    {
        using var scope = f.Services.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
        await repo.SeedCategoriesAsync();
        return (await repo.GetCategoriesAsync()).First().Id;
    }

    [Fact]
    public async Task Contributions_ConfirmsOnce()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = await PostThenFollowAsync(c, "/Contributions?month=2026-12", new() { ["PlannedA"] = "800", ["PlannedB"] = "800" });
        Assert.Contains("bf-flash", html);
        Assert.Contains("Contributions de décembre 2026 enregistrées.", html);
        var again = await c.GetStringAsync("/Contributions?month=2026-12");
        Assert.DoesNotContain("bf-flash", again);
    }

    [Fact]
    public async Task Actuals_Confirms()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var cat = await CategoryAsync(f);
        var html = await PostThenFollowAsync(c, "/Actuals?month=2026-12", new() { ["Rows[0].CategoryId"] = cat.ToString(), ["Rows[0].Amount"] = "120" });
        Assert.Contains("Totaux réels de décembre 2026 enregistrés.", html);
    }

    [Fact]
    public async Task RecurringAndIncome_ConfirmAddition()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var cat = await CategoryAsync(f);
        var rec = await PostThenFollowAsync(c, "/Recurring/Edit", new()
        {
            ["Label"] = "Loyer", ["CategoryId"] = cat.ToString(), ["Amount"] = "800", ["PeriodMonths"] = "1",
            ["Account"] = "Common", ["Start"] = "2026-12",
        });
        Assert.Contains("Dépense « Loyer » ajoutée.", rec);
        var inc = await PostThenFollowAsync(c, "/Incomes/Edit", new()
        {
            ["Member"] = "0", ["Label"] = "Salaire", ["Amount"] = "2100", ["Start"] = "2026-12",
        });
        Assert.Contains("Revenu « Salaire » ajouté.", inc);
    }

    [Fact]
    public async Task ExceptionalAdd_AndOpeningBalance_Confirm()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var cat = await CategoryAsync(f);
        var exc = await PostThenFollowAsync(c, "/Exceptional?handler=Add&month=2026-12", new()
        {
            ["Label"] = "Réparation", ["CategoryId"] = cat.ToString(), ["Amount"] = "90", ["Account"] = "Common",
        }, "/Exceptional?month=2026-12");
        Assert.Contains("Dépense « Réparation » ajoutée.", exc);
        var acc = await PostThenFollowAsync(c, "/Comptes?handler=Opening&account=A&month=2026-12",
            new() { ["OpeningMonth"] = "2026-12", ["OpeningAmount"] = "1000" }, "/Comptes?account=A");
        Assert.Contains("Solde de départ enregistré.", acc);
    }

    [Fact]
    public async Task Categories_ConfirmAddition()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await CategoryAsync(f);
        var html = await PostThenFollowAsync(c, "/Categories?handler=Add", new() { ["NewName"] = "Vacances" }, "/Categories");
        Assert.Contains("Catégorie « Vacances » ajoutée.", html);
    }
}
