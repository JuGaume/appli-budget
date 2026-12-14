using BudgetFoyer.Core;
using BudgetFoyer.Data;
using BudgetFoyer.Web.Charts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages;

public record AccountCard(string Key, string Title, string Color, decimal? Closing, decimal? Variation, bool NoOpening);

public class IndexModel(BudgetRepository repo) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "month")] public string? MonthText { get; set; }

    public YearMonth Month { get; private set; }
    public MonthBudget Budget { get; private set; } = null!;
    public IReadOnlyList<Category> Categories { get; private set; } = [];
    public string SettlementText { get; private set; } = "";
    public string NameA { get; private set; } = "";
    public string NameB { get; private set; } = "";

    public IReadOnlyList<AccountCard> Cards { get; private set; } = [];
    public DonutModel Donut { get; private set; } = null!;

    public bool AnyNoOpening => Cards.Any(c => c.Closing is not null && c.NoOpening);

    public decimal Remaining => Balance;

    public string MonthTitle => MonthLabel(Month, withYear: true);
    public string PreviousLabel => MonthLabel(Month.AddMonths(-1), withYear: false);
    public string NextLabel => MonthLabel(Month.AddMonths(1), withYear: false);

    private static string MonthLabel(YearMonth m, bool withYear)
    {
        var name = Fr.Culture.DateTimeFormat.GetMonthName(m.Month);
        if (!withYear) return name;
        return char.ToUpper(name[0], Fr.Culture) + name[1..] + " " + m.Year;
    }

    public decimal Balance => Budget.TotalIncome - Budget.TotalExpenses;

    public string CategoryName(int id) => Categories.FirstOrDefault(c => c.Id == id)?.Name ?? "?";

    public async Task OnGetAsync()
    {
        Month = CurrentMonth.Resolve(MonthText);
        var data = await repo.LoadAsync();
        Categories = await repo.GetCategoriesAsync();
        Budget = BudgetCalculator.ForMonth(data, Month);

        var (nameA, nameB) = await MemberNames.LoadAsync(repo);
        (NameA, NameB) = (nameA, nameB);
        var current = CurrentMonth.Resolve(null);
        var s = SettlementCalculator.ForMonth(data, Month, current);
        string Name(Member? m) => m == Member.A ? nameA : nameB;
        var settlement = s.Amount == 0m
            ? "Comptes équilibrés"
            : $"{Name(s.From)} doit {Fr.Money(s.Amount)} à {Name(s.To)}";
        SettlementText = Month > current
            ? settlement + " (prévisionnel)"
            : !data.Contributions.Any(c => c.Month == Month)
                && SettlementCalculator.HouseholdPaidBy(data, Member.A, Month) == 0m
                && SettlementCalculator.HouseholdPaidBy(data, Member.B, Month) == 0m
                ? "Aucune contribution saisie pour ce mois"
                : settlement;

        AccountCard Card(string key, Account account, string title)
        {
            var am = AccountCalculator.ForMonth(data, account, Month, current);
            return new AccountCard(key, title, ChartPalette.ForAccount(account), am?.Closing,
                am is null ? null : am.Closing - am.Opening, !AccountCalculator.HasOpening(data, account));
        }

        Cards =
        [
            Card("Common", Account.Common, "Compte commun"),
            Card("A", Account.A, $"Compte de {nameA}"),
            Card("B", Account.B, $"Compte de {nameB}"),
        ];

        Donut = DonutChart.Build(Budget.Lines
            .Select(l => new DonutPart(CategoryName(l.CategoryId), l.Total, ChartPalette.ForCategory(Categories, l.CategoryId)))
            .ToList());
    }
}
