using System.Net;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using BudgetFoyer.Web;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

public class RecurringPagesTests
{
    private static async Task<BudgetData> LoadAsync(TestWebFactory f)
    {
        using var scope = f.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<BudgetRepository>().LoadAsync();
    }

    private static Dictionary<string, string> Recurring(string label = "Nounou", string amount = "500", string period = "1",
        string start = "2026-01", string end = "") => new()
    {
        ["Label"] = label, ["CategoryId"] = "1", ["Amount"] = amount,
        ["PeriodMonths"] = period, ["Start"] = start, ["End"] = end,
    };

    [Fact]
    public async Task Recurring_valid_creation_redirects_and_appears_in_list()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var r = await TestWebFactory.PostFormAsync(c, "/Recurring/Edit", Recurring("Abonnement piscine", "120", "12"));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        var html = await (await c.GetAsync("/Recurring")).Content.ReadAsStringAsync();
        Assert.Contains("Abonnement piscine", html);
        Assert.Contains("Annuelle", html);
        var saved = Assert.Single((await LoadAsync(f)).Recurring);
        Assert.Equal(120m, saved.Amount);
        Assert.Equal(new YearMonth(2026, 1), saved.Start);
        Assert.Null(saved.End);
    }

    [Theory]
    [InlineData("0", "2026-01", "", "supérieur à 0")]
    [InlineData("-5", "2026-01", "", "supérieur à 0")]
    [InlineData("abc", "2026-01", "", "supérieur à 0")]
    [InlineData("10", "2026-05", "2026-04", "fin")]
    public async Task Recurring_invalid_input_shows_error_and_saves_nothing(string amount, string start, string end, string expected)
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var r = await TestWebFactory.PostFormAsync(c, "/Recurring/Edit", Recurring(amount: amount, start: start, end: end));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains(expected, WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
        Assert.Empty((await LoadAsync(f)).Recurring);
    }

    [Fact]
    public async Task Recurring_empty_label_and_invalid_period_are_rejected()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var r1 = await TestWebFactory.PostFormAsync(c, "/Recurring/Edit", Recurring(label: " "));
        Assert.Contains("libellé est obligatoire", WebUtility.HtmlDecode(await r1.Content.ReadAsStringAsync()));
        var r2 = await TestWebFactory.PostFormAsync(c, "/Recurring/Edit", Recurring(period: "2"));
        Assert.Equal(HttpStatusCode.OK, r2.StatusCode);
        Assert.Empty((await LoadAsync(f)).Recurring);
    }

    [Theory]
    [InlineData("12,50")]
    [InlineData("12.50")]
    public async Task Recurring_accepts_comma_and_dot_decimals(string amount)
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var r = await TestWebFactory.PostFormAsync(c, "/Recurring/Edit", Recurring(amount: amount));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal(12.50m, Assert.Single((await LoadAsync(f)).Recurring).Amount);
    }

    [Fact]
    public async Task Recurring_can_be_edited_and_deleted()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await TestWebFactory.PostFormAsync(c, "/Recurring/Edit", Recurring("Ancien"));
        var id = (await LoadAsync(f)).Recurring.Single().Id;

        var edit = await TestWebFactory.PostFormAsync(c, $"/Recurring/Edit?id={id}", Recurring("Nouveau", "42"));
        Assert.Equal(HttpStatusCode.Redirect, edit.StatusCode);
        var item = Assert.Single((await LoadAsync(f)).Recurring);
        Assert.Equal("Nouveau", item.Label);
        Assert.Equal(42m, item.Amount);

        var del = await TestWebFactory.PostFormAsync(c, $"/Recurring?handler=Delete&id={id}", new(), tokenPage: "/Recurring");
        Assert.Equal(HttpStatusCode.Redirect, del.StatusCode);
        Assert.Empty((await LoadAsync(f)).Recurring);
    }

    [Fact]
    public async Task Incomes_create_shows_in_list_and_validates()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var bad = await TestWebFactory.PostFormAsync(c, "/Incomes/Edit",
            new() { ["Member"] = "1", ["Label"] = "Salaire", ["Amount"] = "0", ["Start"] = "2026-01", ["End"] = "" });
        Assert.Equal(HttpStatusCode.OK, bad.StatusCode);
        Assert.Empty((await LoadAsync(f)).Incomes);

        var ok = await TestWebFactory.PostFormAsync(c, "/Incomes/Edit",
            new() { ["Member"] = "1", ["Label"] = "Salaire Bob", ["Amount"] = "2500,00", ["Start"] = "2026-01", ["End"] = "" });
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.Contains("member=B", ok.Headers.Location!.ToString());
        var html = await (await c.GetAsync("/Incomes?member=B")).Content.ReadAsStringAsync();
        Assert.Contains("Salaire Bob", html);
        Assert.DoesNotContain("Salaire Bob", await (await c.GetAsync("/Incomes")).Content.ReadAsStringAsync());
        var inc = Assert.Single((await LoadAsync(f)).Incomes);
        Assert.Equal(Member.B, inc.Member);
        Assert.Equal(2500m, inc.MonthlyAmount);

        var del = await TestWebFactory.PostFormAsync(c, $"/Incomes?handler=Delete&id={inc.Id}&member=B", new(), tokenPage: "/Incomes?member=B");
        Assert.Equal(HttpStatusCode.Redirect, del.StatusCode);
        Assert.Contains("member=B", del.Headers.Location!.ToString());
        Assert.Empty((await LoadAsync(f)).Incomes);
    }

    [Fact]
    public async Task Contributions_empty_actual_falls_back_to_planned_and_updates_existing_row()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var form = () => new Dictionary<string, string>
        {
            ["PlannedA"] = "1000", ["ActualA"] = "", ["PlannedB"] = "800,50", ["ActualB"] = "750",
        };

        var r = await TestWebFactory.PostFormAsync(c, "/Contributions?month=2026-11", form());
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        var data = await LoadAsync(f);
        var a = data.Contributions.Single(x => x.Member == Member.A);
        var b = data.Contributions.Single(x => x.Member == Member.B);
        Assert.Equal(new YearMonth(2026, 11), a.Month);
        Assert.Null(a.Actual);
        Assert.Equal(1000m, a.Effective);
        Assert.Equal(800.50m, b.Planned);
        Assert.Equal(750m, b.Effective);

        // second save updates instead of duplicating
        var second = form();
        second["PlannedA"] = "1100";
        await TestWebFactory.PostFormAsync(c, "/Contributions?month=2026-11", second);
        data = await LoadAsync(f);
        Assert.Equal(2, data.Contributions.Count);
        Assert.Equal(1100m, data.Contributions.Single(x => x.Member == Member.A).Planned);

        var html = await (await c.GetAsync("/Contributions?month=2026-11")).Content.ReadAsStringAsync();
        Assert.Contains("Alice", html);
        Assert.Contains("Bob", html);
    }

    [Fact]
    public async Task Contributions_invalid_month_falls_back_to_current_month()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var r = await c.GetAsync("/Contributions?month=pas-un-mois");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains($"value=\"{YearMonth.Parse(DateTime.Today.ToString("yyyy-MM"))}\"", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Menu_links_are_present()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = await (await c.GetAsync("/Recurring")).Content.ReadAsStringAsync();
        Assert.Contains("Dépenses habituelles", html);
        Assert.Contains("Revenus", html);
        Assert.Contains("Contributions", html);
    }

    [Theory]
    [InlineData("12.50", 12.50)]
    [InlineData("12,50", 12.50)]
    [InlineData("1 234,56", 1234.56)]
    [InlineData("45,90", 45.90)]
    [InlineData("12", 12)]
    public void MoneyParser_accepts_up_to_two_decimals(string text, double expected)
    {
        Assert.True(MoneyParser.TryParse(text, out var v));
        Assert.Equal((decimal)expected, v);
    }

    [Theory]
    [InlineData("1.200")]
    [InlineData("12.345")]
    [InlineData("12,345")]
    [InlineData("0,005")]
    public void MoneyParser_rejects_more_than_two_decimals(string text) =>
        Assert.False(MoneyParser.TryParse(text, out _));

    [Fact]
    public async Task Recurring_amount_with_three_decimals_is_rejected_not_rounded()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var r = await TestWebFactory.PostFormAsync(c, "/Recurring/Edit", Recurring(amount: "1.200"));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Empty((await LoadAsync(f)).Recurring);
    }

    [Fact]
    public async Task CreateRecurring_OnPersonalHouseholdAccount()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var form = Recurring("Cantine");
        form["Account"] = "A"; form["IsHousehold"] = "true";
        var r = await TestWebFactory.PostFormAsync(c, "/Recurring/Edit", form);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var saved = Assert.Single((await LoadAsync(f)).Recurring);
        Assert.Equal(Account.A, saved.Account);
        Assert.True(saved.IsHousehold);
        Assert.Contains("account=A", r.Headers.Location!.ToString());
        var tabA = WebUtility.HtmlDecode(await (await c.GetAsync("/Recurring?account=A")).Content.ReadAsStringAsync());
        Assert.Contains("Cantine", tabA);
        Assert.Contains("<th>Dépense du foyer</th>", tabA);
        Assert.Contains("<td>Oui</td>", tabA);
        var common = await (await c.GetAsync("/Recurring")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("Cantine", common);
    }

    [Fact]
    public async Task Recurring_TabsListEachAccountSeparately()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await TestWebFactory.PostFormAsync(c, "/Recurring/Edit", Recurring("Loyer", "1000"));
        var perso = Recurring("Fortuneo PEA", "50"); perso["Account"] = "B";
        var saved = await TestWebFactory.PostFormAsync(c, "/Recurring/Edit", perso);
        await c.GetAsync(saved.Headers.Location!); // comme le navigateur : la confirmation s'affiche sur la page de redirection

        var common = WebUtility.HtmlDecode(await (await c.GetAsync("/Recurring")).Content.ReadAsStringAsync());
        Assert.Contains("Loyer", common);
        Assert.DoesNotContain("Fortuneo PEA", common);
        Assert.DoesNotContain("Dépense du foyer", common);
        Assert.Matches("class=\"nav-link active\" aria-current=\"page\"[^>]*>Commun", common);
        Assert.Contains("href=\"/Recurring?account=A\"", common);
        Assert.Contains("href=\"/Recurring?account=B\"", common);

        var bob = WebUtility.HtmlDecode(await (await c.GetAsync("/Recurring?account=b")).Content.ReadAsStringAsync());
        Assert.Contains("Fortuneo PEA", bob);
        Assert.DoesNotContain("Loyer", bob);
        Assert.Matches("class=\"nav-link active\" aria-current=\"page\"[^>]*>Bob", bob);
        Assert.Contains("href=\"/Recurring/Edit?account=B\"", bob);
    }

    [Fact]
    public async Task Recurring_NewFromTab_PrefillsAccount_AndDeleteStaysOnTab()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var edit = await (await c.GetAsync("/Recurring/Edit?account=A")).Content.ReadAsStringAsync();
        Assert.Matches("<option value=\"A\" selected", edit);
        Assert.Contains("href=\"/Recurring?account=A\"", edit);

        var form = Recurring("Sport"); form["Account"] = "A";
        await TestWebFactory.PostFormAsync(c, "/Recurring/Edit", form);
        var id = Assert.Single((await LoadAsync(f)).Recurring).Id;
        var del = await TestWebFactory.PostFormAsync(c, $"/Recurring?handler=Delete&id={id}&account=A", new(), "/Recurring?account=A");
        Assert.Equal(HttpStatusCode.Redirect, del.StatusCode);
        Assert.Contains("account=A", del.Headers.Location!.ToString());
        Assert.Empty((await LoadAsync(f)).Recurring);
    }

    [Fact]
    public async Task EditRecurring_RoundTripsAccount()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var form = Recurring("Sport");
        form["Account"] = "B";
        await TestWebFactory.PostFormAsync(c, "/Recurring/Edit", form);
        var id = (await LoadAsync(f)).Recurring.Single().Id;

        var html = await (await c.GetAsync($"/Recurring/Edit?id={id}")).Content.ReadAsStringAsync();
        Assert.Matches("<option value=\"B\" selected[^>]*>Bob</option>", html);
        Assert.DoesNotMatch("id=\"IsHousehold\"[^>]*checked", html);

        var again = Recurring("Sport");
        again["Account"] = "B";
        await TestWebFactory.PostFormAsync(c, $"/Recurring/Edit?id={id}", again);
        var saved = Assert.Single((await LoadAsync(f)).Recurring);
        Assert.Equal(Account.B, saved.Account);
        Assert.False(saved.IsHousehold);
    }

    [Fact]
    public async Task Recurring_DefaultAccountIsCommon()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = await (await c.GetAsync("/Recurring/Edit")).Content.ReadAsStringAsync();
        Assert.Matches("<option value=\"Common\" selected[^>]*>Commun</option>", html);
    }

    [Theory]
    [InlineData("7")]
    [InlineData("3")]
    [InlineData("Zed")]
    public async Task Recurring_UnknownAccountIsRejected(string account)
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var form = Recurring();
        form["Account"] = account;
        var r = await TestWebFactory.PostFormAsync(c, "/Recurring/Edit", form);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Compte inconnu.", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
        Assert.Empty((await LoadAsync(f)).Recurring);
    }

    [Fact]
    public async Task Incomes_TabsPerPerson_AndNewFromTabPrefillsPerson()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            await repo.AddAsync(new Income { Member = Member.A, Label = "Salaire Alice", MonthlyAmount = 2000m, Start = new YearMonth(2026, 1) });
            await repo.AddAsync(new Income { Member = Member.B, Label = "Salaire Bob", MonthlyAmount = 2500m, Start = new YearMonth(2026, 1) });
        }

        var alice = await (await c.GetAsync("/Incomes")).Content.ReadAsStringAsync();
        Assert.Contains("Salaire Alice", alice);
        Assert.DoesNotContain("Salaire Bob", alice);
        Assert.Matches("class=\"nav-link active\" aria-current=\"page\"[^>]*>Alice", alice);
        Assert.Contains("href=\"/Incomes?member=B\"", alice);
        Assert.DoesNotContain("Commun", alice);

        var bob = await (await c.GetAsync("/Incomes?member=b")).Content.ReadAsStringAsync();
        Assert.Contains("Salaire Bob", bob);
        Assert.Contains("href=\"/Incomes/Edit?member=B\"", bob);

        var edit = await (await c.GetAsync("/Incomes/Edit?member=B")).Content.ReadAsStringAsync();
        Assert.Matches("<option value=\"1\" selected[^>]*>Bob</option>", edit);
        Assert.Contains("href=\"/Incomes?member=B\"", edit);
    }

    [Fact]
    public async Task Page_IsExplained()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await TestWebFactory.PostFormAsync(c, "/Recurring/Edit", Recurring("Piscine", "120", "12", start: DateTime.Today.ToString("yyyy-MM")));
        var common = WebUtility.HtmlDecode(await c.GetStringAsync("/Recurring"));
        Assert.Contains("bf-banner", common);
        Assert.Contains("reviennent régulièrement", common);
        Assert.Contains("ramené au mois", common);
        Assert.Contains("payées par le compte commun", common);
        Assert.Contains("Sans fin", common);
        var a = WebUtility.HtmlDecode(await c.GetStringAsync("/Recurring?account=A"));
        Assert.Contains("payées depuis le compte de Alice", a);
        Assert.Contains("comptée dans les dépenses du foyer", a);
    }

    [Fact]
    public async Task IncomesPage_IsExplained()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            await repo.AddAsync(new Income { Member = Member.B, Label = "Salaire", MonthlyAmount = 2000, Start = new YearMonth(DateTime.Today.Year, DateTime.Today.Month) });
        }
        var a = WebUtility.HtmlDecode(await c.GetStringAsync("/Incomes"));
        Assert.Contains("<title>Revenus du foyer", a);
        Assert.Contains("bf-banner", a);
        Assert.Contains("net", a);
        Assert.Contains("Revenus du foyer", a);
        Assert.Contains("une prime", a);
        Assert.Contains("Revenus versés sur le compte de Alice", a);
        var b = WebUtility.HtmlDecode(await c.GetStringAsync("/Incomes?member=B"));
        Assert.Contains("Revenus versés sur le compte de Bob", b);
        Assert.Contains("Sans fin", b);
        Assert.Contains("Montant net par mois", b);
    }

    [Fact]
    public async Task IncomesPage_ShowsMonthsInFull_WithSortKeys()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            await repo.AddAsync(new Income { Member = Member.A, Label = "Prime", MonthlyAmount = 500, Start = new YearMonth(2026, 12), End = new YearMonth(2027, 1) });
        }
        var a = WebUtility.HtmlDecode(await c.GetStringAsync("/Incomes"));
        Assert.Contains("data-sort=\"2026-12\">décembre 2026", a);
        Assert.Contains("data-sort=\"2027-01\">janvier 2027", a);
        Assert.Contains("Revenus en cours en " + Fr.Month(CurrentMonth.Resolve(null)), a);
    }

    [Theory]
    [InlineData(98.5, "98,50")]
    [InlineData(655, "655")]
    [InlineData(-250.5, "-250,50")]
    [InlineData(1234.56, "1234,56")]
    public void MoneyParser_ToField_UsesFrenchComma_AndRoundTrips(double value, string expected)
    {
        var field = MoneyParser.ToField((decimal)value);
        Assert.Equal(expected, field);
        Assert.True(MoneyParser.TryParse(field, out var back));
        Assert.Equal((decimal)value, back);
    }

    [Fact]
    public void Fr_Month_IsWrittenInFull()
    {
        Assert.Equal("décembre 2026", Fr.Month(new YearMonth(2026, 12)));
        Assert.Equal("janvier 2027", Fr.Month(new YearMonth(2027, 1)));
    }

    [Fact]
    public async Task RecurringPage_ShowsMonthsInFull_AndSortsByDate()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        await TestWebFactory.PostFormAsync(c, "/Recurring/Edit", Recurring("Piscine", "120", "12", start: "2026-01", end: "2027-06"));
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/Recurring"));
        Assert.Contains("<td class=\"text-nowrap\" data-sort=\"2026-01\">janvier 2026</td>", html);
        Assert.Contains("<td class=\"text-nowrap\" data-sort=\"2027-06\">juin 2027</td>", html);
        var now = new YearMonth(DateTime.Today.Year, DateTime.Today.Month);
        Assert.Contains("Dépenses en cours en " + Fr.Month(now), html);
    }

    [Fact]
    public async Task RecurringEdit_ExplainsFields()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/Recurring/Edit"));
        Assert.Contains("bf-banner", html);
        Assert.Contains("Montant à chaque échéance", html);
        Assert.Contains("Laissez vide si la dépense continue", html);
        Assert.Matches("<input[^>]*class=\"form-control text-end\"[^>]*id=\"Amount\"", html);
    }

    [Fact]
    public async Task IncomeEdit_ExplainsFields()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/Incomes/Edit"));
        Assert.Contains("bf-banner", html);
        Assert.Contains(">Personne</label>", html);
        Assert.Contains("Laissez vide si le revenu continue", html);
        Assert.Matches("<input[^>]*class=\"form-control text-end\"[^>]*id=\"Amount\"", html);
    }
}
