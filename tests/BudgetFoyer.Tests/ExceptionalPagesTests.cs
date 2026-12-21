using BudgetFoyer.Web;
using System.Net;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

public class ExceptionalPagesTests
{
    private static async Task<BudgetData> LoadAsync(TestWebFactory f)
    {
        using var scope = f.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<BudgetRepository>().LoadAsync();
    }

    private static async Task<int> CategoryCountAsync(TestWebFactory f)
    {
        using var scope = f.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<BudgetRepository>().GetCategoriesAsync()).Count;
    }

    private static Dictionary<string, string> Quick(string label = "Cadeau", string amount = "45,90") => new()
    {
        ["Label"] = label, ["CategoryId"] = "1", ["Amount"] = amount,
    };

    [Fact]
    public async Task Exceptional_quick_add_appears_in_chosen_month_only_and_parses_comma()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var r = await TestWebFactory.PostFormAsync(c, "/Exceptional?handler=Add&month=2026-11", Quick(), tokenPage: "/Exceptional?month=2026-11");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        var saved = Assert.Single((await LoadAsync(f)).Exceptional);
        Assert.Equal(45.90m, saved.Amount);
        Assert.Equal(new YearMonth(2026, 11), saved.Month);

        var nov = await (await c.GetAsync("/Exceptional?month=2026-11")).Content.ReadAsStringAsync();
        Assert.Contains("Cadeau", nov);
        var dec = await (await c.GetAsync("/Exceptional?month=2026-12")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("Cadeau", dec);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("abc")]
    public async Task Exceptional_invalid_amount_is_rejected(string amount)
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var r = await TestWebFactory.PostFormAsync(c, "/Exceptional?handler=Add&month=2026-11", Quick(amount: amount), tokenPage: "/Exceptional?month=2026-11");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("supérieur à 0", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
        Assert.Empty((await LoadAsync(f)).Exceptional);
    }

    [Fact]
    public async Task Exceptional_empty_label_is_rejected()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var r = await TestWebFactory.PostFormAsync(c, "/Exceptional?handler=Add&month=2026-11", Quick(label: " "), tokenPage: "/Exceptional?month=2026-11");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("libellé est obligatoire", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
        Assert.Empty((await LoadAsync(f)).Exceptional);
    }

    [Fact]
    public async Task Exceptional_edit_and_delete()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await TestWebFactory.PostFormAsync(c, "/Exceptional?handler=Add&month=2026-11", Quick(), tokenPage: "/Exceptional?month=2026-11");
        var id = (await LoadAsync(f)).Exceptional.Single().Id;

        var edit = await TestWebFactory.PostFormAsync(c, $"/Exceptional/Edit?id={id}", new()
        {
            ["Month"] = "2026-12", ["Label"] = "Cadeau Noël", ["CategoryId"] = "2", ["Amount"] = "60",
        });
        Assert.Equal(HttpStatusCode.Redirect, edit.StatusCode);
        var e = (await LoadAsync(f)).Exceptional.Single();
        Assert.Equal(new YearMonth(2026, 12), e.Month);
        Assert.Equal("Cadeau Noël", e.Label);
        Assert.Equal(2, e.CategoryId);
        Assert.Equal(60m, e.Amount);

        var del = await TestWebFactory.PostFormAsync(c, $"/Exceptional?handler=Delete&id={id}&month=2026-12", new(), tokenPage: "/Exceptional?month=2026-12");
        Assert.Equal(HttpStatusCode.Redirect, del.StatusCode);
        Assert.Empty((await LoadAsync(f)).Exceptional);
    }

    [Fact]
    public async Task Exceptional_edit_unknown_id_is_404()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/Exceptional/Edit?id=999")).StatusCode);
    }

    private static async Task<Dictionary<string, string>> ActualsFormAsync(TestWebFactory f, Func<int, string> amountFor)
    {
        var n = await CategoryCountAsync(f);
        var form = new Dictionary<string, string>();
        for (var i = 0; i < n; i++)
        {
            form[$"Rows[{i}].CategoryId"] = (i + 1).ToString();
            form[$"Rows[{i}].Amount"] = amountFor(i + 1);
        }
        return form;
    }

    [Fact]
    public async Task Actuals_set_then_cleared_deletes_row_and_zero_is_kept()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        const string url = "/Actuals?month=2026-11";

        var r = await TestWebFactory.PostFormAsync(c, url, await ActualsFormAsync(f, id => id == 1 ? "123,45" : id == 2 ? "0" : ""));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var data = await LoadAsync(f);
        Assert.Equal(2, data.Actuals.Count);
        Assert.Equal(123.45m, data.Actuals.Single(a => a.CategoryId == 1).Amount);
        Assert.Equal(0m, data.Actuals.Single(a => a.CategoryId == 2).Amount);
        Assert.All(data.Actuals, a => Assert.Equal(new YearMonth(2026, 11), a.Month));

        // update, not duplicate; clear category 1
        await TestWebFactory.PostFormAsync(c, url, await ActualsFormAsync(f, id => id == 2 ? "10" : ""));
        data = await LoadAsync(f);
        var only = Assert.Single(data.Actuals);
        Assert.Equal(2, only.CategoryId);
        Assert.Equal(10m, only.Amount);
    }

    [Fact]
    public async Task Actuals_negative_amount_rejected_and_nothing_saved()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var r = await TestWebFactory.PostFormAsync(c, "/Actuals?month=2026-11", await ActualsFormAsync(f, id => id == 1 ? "50" : id == 2 ? "-5" : ""));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("positif ou nul", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
        Assert.Empty((await LoadAsync(f)).Actuals);
    }

    [Fact]
    public async Task Exceptional_CommonStoresNotHousehold()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var form = Quick();
        form["Account"] = "Common"; form["IsHousehold"] = "true";
        var r = await TestWebFactory.PostFormAsync(c, "/Exceptional?handler=Add&month=2026-11", form, tokenPage: "/Exceptional?month=2026-11");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var saved = Assert.Single((await LoadAsync(f)).Exceptional);
        Assert.Equal(Account.Common, saved.Account);
        Assert.False(saved.IsHousehold);
    }

    [Fact]
    public async Task Exceptional_PersonalHouseholdAddedAndEdited()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var form = Quick();
        form["Account"] = "B"; form["IsHousehold"] = "true";
        await TestWebFactory.PostFormAsync(c, "/Exceptional?handler=Add&month=2026-11", form, tokenPage: "/Exceptional?month=2026-11");
        var saved = Assert.Single((await LoadAsync(f)).Exceptional);
        Assert.Equal(Account.B, saved.Account);
        Assert.True(saved.IsHousehold);
        var common = await (await c.GetAsync("/Exceptional?month=2026-11")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("<td>Oui</td>", common);
        var bob = WebUtility.HtmlDecode(await (await c.GetAsync("/Exceptional?month=2026-11&account=B")).Content.ReadAsStringAsync());
        Assert.Contains("<th>Dépense du foyer</th>", bob);
        Assert.Contains("<td>Oui</td>", bob);

        var edit = new Dictionary<string, string>
        {
            ["Month"] = "2026-11", ["Label"] = "Cadeau", ["CategoryId"] = "1", ["Amount"] = "10", ["Account"] = "A",
        };
        var r = await TestWebFactory.PostFormAsync(c, $"/Exceptional/Edit?id={saved.Id}", edit);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("account=A", r.Headers.Location!.ToString());
        var after = Assert.Single((await LoadAsync(f)).Exceptional);
        Assert.Equal(Account.A, after.Account);
        Assert.False(after.IsHousehold);
    }

    [Fact]
    public async Task Exceptional_TabsSplitByAccount_AndLinksKeepMonthAndTab()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var commun = Quick(); commun["Label"] = "Frigo";
        var add = await TestWebFactory.PostFormAsync(c, "/Exceptional?handler=Add&month=2026-11", commun, tokenPage: "/Exceptional?month=2026-11");
        Assert.Contains("account=Common", add.Headers.Location!.ToString());
        var perso = Quick(); perso["Label"] = "Livre"; perso["Account"] = "A";
        add = await TestWebFactory.PostFormAsync(c, "/Exceptional?handler=Add&month=2026-11&account=Common", perso, tokenPage: "/Exceptional?month=2026-11");
        Assert.Contains("account=A", add.Headers.Location!.ToString());
        await c.GetAsync(add.Headers.Location!); // comme le navigateur : la confirmation s'affiche sur la page de redirection

        var common = WebUtility.HtmlDecode(await (await c.GetAsync("/Exceptional?month=2026-11")).Content.ReadAsStringAsync());
        Assert.Contains("Frigo", common);
        Assert.DoesNotContain("Livre", common);
        Assert.Matches("class=\"nav-link active\" aria-current=\"page\"[^>]*>Commun", common);
        Assert.Contains("href=\"/Exceptional?month=2026-11&account=A\"", common.Replace("&amp;", "&"));

        var alice = WebUtility.HtmlDecode(await (await c.GetAsync("/Exceptional?month=2026-11&account=A")).Content.ReadAsStringAsync());
        Assert.Contains("Livre", alice);
        Assert.DoesNotContain("Frigo", alice);
        Assert.Matches("<option value=\"A\" selected", alice);
        Assert.Contains("month=2026-10&account=A", alice.Replace("&amp;", "&"));

        var id = (await LoadAsync(f)).Exceptional.Single(e => e.Label == "Livre").Id;
        var del = await TestWebFactory.PostFormAsync(c, $"/Exceptional?handler=Delete&id={id}&month=2026-11&account=A", new(),
            "/Exceptional?month=2026-11&account=A");
        Assert.Contains("account=A", del.Headers.Location!.ToString());
        Assert.DoesNotContain((await LoadAsync(f)).Exceptional, e => e.Label == "Livre");
    }

    [Fact]
    public async Task Exceptional_UnknownAccountIsRejected()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var form = Quick();
        form["Account"] = "9";
        var r = await TestWebFactory.PostFormAsync(c, "/Exceptional?handler=Add&month=2026-11", form, tokenPage: "/Exceptional?month=2026-11");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Compte inconnu.", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
        Assert.Empty((await LoadAsync(f)).Exceptional);
    }

    [Fact]
    public async Task Page_IsExplained()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var now = new YearMonth(DateTime.Today.Year, DateTime.Today.Month);
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            var cat = (await repo.GetCategoriesAsync()).First().Id;
            await repo.AddAsync(new ExceptionalExpense { Label = "Frigo", CategoryId = cat, Amount = 450, Month = now });
        }
        var common = System.Net.WebUtility.HtmlDecode(await c.GetStringAsync("/Exceptional?month=" + now));
        Assert.Contains("bf-banner", common);
        Assert.Contains("une seule fois", common);
        Assert.Contains("total réel", common);
        Assert.Contains("Ajouter une dépense en " + Fr.Month(now), common);
        Assert.Contains("<strong>" + Fr.Month(now) + "</strong>", common);
        Assert.Contains("Dépenses payées par le compte commun", common);
        Assert.Contains("Total du mois", common);
        var a = System.Net.WebUtility.HtmlDecode(await c.GetStringAsync("/Exceptional?account=A&month=" + now));
        Assert.Contains("payées depuis le compte de Alice", a);
        Assert.Contains("comptée dans les dépenses du foyer", a);
    }

    [Fact]
    public async Task ExceptionalForms_AmountRightAligned_EditExplained()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var index = System.Net.WebUtility.HtmlDecode(await c.GetStringAsync("/Exceptional"));
        Assert.Matches("<input[^>]*class=\"form-control text-end\"[^>]*id=\"Amount\"", index);
        int id;
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            await repo.SeedCategoriesAsync();
            var cat = (await repo.GetCategoriesAsync()).First().Id;
            var e = new ExceptionalExpense { Label = "Réparation", CategoryId = cat, Amount = 90, Month = new YearMonth(2026, 12) };
            await repo.AddAsync(e);
            id = e.Id;
        }
        var edit = System.Net.WebUtility.HtmlDecode(await c.GetStringAsync($"/Exceptional/Edit?id={id}"));
        Assert.Contains("bf-banner", edit);
        Assert.Contains("Mois de la dépense", edit);
        Assert.Matches("<input[^>]*class=\"form-control text-end\"[^>]*id=\"Amount\"", edit);
    }
}
