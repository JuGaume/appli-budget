using BudgetFoyer.Core;
using System.Text.RegularExpressions;
using BudgetFoyer.Data;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

public class ForecastTests
{
    private static BudgetData Data(
        IEnumerable<RecurringExpense>? recurring = null,
        IEnumerable<Income>? incomes = null)
        => new(
            (recurring ?? []).ToList(),
            (incomes ?? []).ToList(),
            new List<ExceptionalExpense>(),
            new List<CategoryActual>(),
            new List<Contribution>());

    private static readonly YearMonth Nov = new(2026, 11);

    [Fact]
    public void Returns12ConsecutiveMonths_AcrossYearBoundary()
    {
        var rows = ForecastCalculator.Next12(Data(), Nov, Nov);

        Assert.Equal(12, rows.Count);
        Assert.Equal(Nov, rows[0].Month);
        Assert.Equal(new YearMonth(2027, 10), rows[11].Month);
        for (var i = 1; i < 12; i++)
            Assert.Equal(rows[i - 1].Month.AddMonths(1), rows[i].Month);
    }

    [Fact]
    public void ExpenseEndingMidway_ChangesNetFromNextMonth()
    {
        var data = Data(
            recurring: [new RecurringExpense { CategoryId = 1, Amount = 100, PeriodMonths = 1, Start = new YearMonth(2026, 1), End = new YearMonth(2027, 1) }],
            incomes: [new Income { MonthlyAmount = 300, Start = new YearMonth(2026, 1) }]);

        var rows = ForecastCalculator.Next12(data, Nov, Nov);

        Assert.Equal(200m, rows[2].Net); // 2027-01
        Assert.Equal(100m, rows[2].Expenses);
        Assert.Equal(300m, rows[3].Net); // 2027-02
        Assert.Equal(0m, rows[3].Expenses);
    }

    [Fact]
    public void Cumulative_IsRunningSumOfNet()
    {
        var data = Data(
            recurring: [new RecurringExpense { CategoryId = 1, Amount = 100, PeriodMonths = 1, Start = new YearMonth(2026, 1) }],
            incomes: [new Income { MonthlyAmount = 250, Start = new YearMonth(2026, 1) }]);

        var rows = ForecastCalculator.Next12(data, Nov, Nov);

        Assert.Equal(150m, rows[0].Cumulative);
        Assert.Equal(300m, rows[1].Cumulative);
        Assert.Equal(1800m, rows[11].Cumulative);
    }

    [Fact]
    public void EmptyData_GivesTwelveZeroRows()
    {
        var rows = ForecastCalculator.Next12(Data(), Nov, Nov);

        Assert.Equal(12, rows.Count);
        Assert.All(rows, r =>
        {
            Assert.Equal(0m, r.Income);
            Assert.Equal(0m, r.Expenses);
            Assert.Equal(0m, r.Net);
            Assert.Equal(0m, r.Cumulative);
        });
    }

    [Fact]
    public void Next12_IncludesAccountClosingBalances()
    {
        var data = Data(incomes: [new Income { Member = Member.A, MonthlyAmount = 250, Start = new YearMonth(2026, 1) }])
            with { Openings = [new AccountOpening { Account = Account.A, Month = new YearMonth(2026, 1), Balance = 100 }] };

        var rows = ForecastCalculator.Next12(data, Nov, Nov);

        foreach (var i in new[] { 0, 11 })
        {
            Assert.Equal(AccountCalculator.ForMonth(data, Account.Common, rows[i].Month, Nov)?.Closing, rows[i].BalanceCommon);
            Assert.Equal(AccountCalculator.ForMonth(data, Account.A, rows[i].Month, Nov)!.Closing, rows[i].BalanceA);
            Assert.Equal(AccountCalculator.ForMonth(data, Account.B, rows[i].Month, Nov)?.Closing, rows[i].BalanceB);
        }
        Assert.NotNull(rows[0].BalanceA);
    }

    [Fact]
    public void Next12_BalanceNullBeforeStart()
    {
        var data = Data() with { Openings = [new AccountOpening { Account = Account.A, Month = new YearMonth(2027, 2), Balance = 50 }] };

        var rows = ForecastCalculator.Next12(data, Nov, Nov);

        Assert.Null(rows[0].BalanceA); // 2026-11
        Assert.Null(rows[2].BalanceA); // 2027-01
        Assert.Equal(50m, rows[3].BalanceA); // 2027-02
    }

    [Fact]
    public async Task Forecast_ShowsAccountColumns()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var body = await c.GetStringAsync("/Forecast");
        Assert.Contains("Compte commun", body);
        Assert.Contains("Compte de Alice", body);
        Assert.Contains("Compte de Bob", body);
    }

    private static async Task<string> CurveBodyAsync()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            await repo.SetOpeningAsync(Account.Common, new YearMonth(2026, 1), 1000);
            await repo.SetOpeningAsync(Account.A, new YearMonth(2026, 1), 500);
            await repo.SetOpeningAsync(Account.B, new YearMonth(2026, 4), 200);
        }
        return await c.GetStringAsync("/Forecast?from=2026-01");
    }

    [Fact]
    public async Task Forecast_ShowsCurveWithThreeSeries()
    {
        var body = await CurveBodyAsync();
        Assert.Contains("Soldes des comptes sur 12 mois", body);
        Assert.Equal(3, Regex.Matches(body, "<polyline").Count);
        Assert.Contains("stroke=\"#2F5BEA\"", body);
        Assert.Contains("stroke=\"#E8873A\"", body);
        Assert.Contains("stroke=\"#14A39A\"", body);
        Assert.Contains("role=\"img\"", body);
        Assert.Matches("aria-label=\"[^\"]*Compte commun", body);
        Assert.Contains("janv.", body);
    }

    [Fact]
    public async Task Forecast_CurveSkipsNotStartedMonths()
    {
        var body = await CurveBodyAsync();
        Assert.Equal(12, Regex.Matches(body, "<circle[^>]*fill=\"#2F5BEA\"").Count);
        Assert.Equal(9, Regex.Matches(body, "<circle[^>]*fill=\"#14A39A\"").Count);
    }

    [Fact]
    public async Task Forecast_TableStillThere()
    {
        var body = await CurveBodyAsync();
        foreach (var h in new[] { "Revenus", "Dépenses du foyer", "Reste du mois", "Reste cumulé", "Compte de Alice", "Compte de Bob" })
            Assert.Contains(h, body);
        Assert.Contains("<table", body);
    }

    [Fact]
    public async Task Forecast_IsExplained()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = System.Net.WebUtility.HtmlDecode(await c.GetStringAsync("/Forecast"));
        Assert.Contains("<title>Prévisionnel du foyer", html);
        Assert.Contains("Prévisionnel du foyer sur 12 mois", html);
        Assert.Contains("bf-banner", html);
        Assert.Contains("revenus de Alice et Bob", html);
        Assert.Contains("dépenses du compte commun", html);
        Assert.Contains("« dépense du foyer »", html);
        Assert.Contains("Reste du mois", html);
        Assert.Contains("Reste cumulé", html);
        Assert.Contains("solde en fin de mois", html);
        Assert.Contains("contributions", html);
    }

    [Fact]
    public async Task Forecast_NavigationAndNegativesMatchOtherPages()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            await repo.SeedCategoriesAsync();
            var cat = (await repo.GetCategoriesAsync()).First().Id;
            await repo.AddAsync(new RecurringExpense { Label = "Loyer", CategoryId = cat, Amount = 800, Start = new YearMonth(2026, 1) });
        }
        var html = System.Net.WebUtility.HtmlDecode(await c.GetStringAsync("/Forecast?from=2026-01"));
        Assert.Contains("Mois précédent", html);
        Assert.Contains("Mois suivant", html);
        Assert.Contains("12 mois à partir de janvier 2026", html);
        Assert.Matches("<td class=\"text-end bf-down\">-?−?800", html.Replace("\u202f", "").Replace("\u00a0", ""));
    }

    [Fact]
    public async Task Forecast_MonthColumnInFull_WithSortKey()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = System.Net.WebUtility.HtmlDecode(await c.GetStringAsync("/Forecast?from=2026-12"));
        Assert.Contains("<td class=\"text-nowrap\" data-sort=\"2026-12\">décembre 2026</td>", html);
        Assert.Contains("<td class=\"text-nowrap\" data-sort=\"2027-01\">janvier 2027</td>", html);
        Assert.Contains("Détail mois par mois", html);
    }
}
