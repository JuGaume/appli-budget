using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages;

public class IndexModel(BudgetRepository repo, UserManager<ApplicationUser> users) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "month")] public string? MonthText { get; set; }

    public YearMonth Month { get; private set; }
    public MonthBudget Budget { get; private set; } = null!;
    public IReadOnlyList<Category> Categories { get; private set; } = [];
    public string SettlementText { get; private set; } = "";

    public decimal Balance => Budget.TotalIncome - Budget.TotalExpenses;

    public string CategoryName(int id) => Categories.FirstOrDefault(c => c.Id == id)?.Name ?? "?";

    public async Task OnGetAsync()
    {
        Month = CurrentMonth.Resolve(MonthText);
        var data = await repo.LoadAsync();
        Categories = await repo.GetCategoriesAsync();
        Budget = BudgetCalculator.ForMonth(data, Month);

        var (nameA, nameB) = await MemberNames.LoadAsync(users);
        var s = SettlementCalculator.ForMonth(data.Contributions, Month);
        string Name(Member? m) => m == Member.A ? nameA : nameB;
        SettlementText = !data.Contributions.Any(c => c.Month == Month)
            ? "Aucune contribution saisie pour ce mois"
            : s.Amount == 0m
            ? "Comptes équilibrés"
            : $"{Name(s.From)} doit {Fr.Money(s.Amount)} à {Name(s.To)}";
    }
}
