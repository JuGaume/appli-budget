using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages;

public class IndexModel(BudgetRepository repo) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "month")] public string? MonthText { get; set; }

    public YearMonth Month { get; private set; }
    public MonthBudget Budget { get; private set; } = null!;
    public IReadOnlyList<Category> Categories { get; private set; } = [];
    public string SettlementText { get; private set; } = "";

    public IReadOnlyList<(string Key, string Title, decimal? Closing)> Closings { get; private set; } = [];

    public decimal Balance => Budget.TotalIncome - Budget.TotalExpenses;

    public string CategoryName(int id) => Categories.FirstOrDefault(c => c.Id == id)?.Name ?? "?";

    public async Task OnGetAsync()
    {
        Month = CurrentMonth.Resolve(MonthText);
        var data = await repo.LoadAsync();
        Categories = await repo.GetCategoriesAsync();
        Budget = BudgetCalculator.ForMonth(data, Month);

        var (nameA, nameB) = await MemberNames.LoadAsync(repo);
        var s = SettlementCalculator.ForMonth(data, Month, CurrentMonth.Resolve(null));
        string Name(Member? m) => m == Member.A ? nameA : nameB;
        SettlementText = !data.Contributions.Any(c => c.Month == Month)
            && SettlementCalculator.HouseholdPaidBy(data, Member.A, Month) == 0m
            && SettlementCalculator.HouseholdPaidBy(data, Member.B, Month) == 0m
            ? "Aucune contribution saisie pour ce mois"
            : s.Amount == 0m
            ? "Comptes équilibrés"
            : $"{Name(s.From)} doit {Fr.Money(s.Amount)} à {Name(s.To)}";

        var current = CurrentMonth.Resolve(null);
        Closings =
        [
            ("Common", "Compte commun", AccountCalculator.ForMonth(data, Account.Common, Month, current)?.Closing),
            ("A", $"Compte de {nameA}", AccountCalculator.ForMonth(data, Account.A, Month, current)?.Closing),
            ("B", $"Compte de {nameB}", AccountCalculator.ForMonth(data, Account.B, Month, current)?.Closing),
        ];
    }
}
