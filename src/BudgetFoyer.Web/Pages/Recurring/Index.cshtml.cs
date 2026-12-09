using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages.Recurring;

public class IndexModel(BudgetRepository repo) : PageModel
{
    public IReadOnlyList<RecurringExpense> Items { get; private set; } = [];
    public IReadOnlyDictionary<int, string> CategoryNames { get; private set; } = new Dictionary<int, string>();

    public string NameA { get; private set; } = "A";
    public string NameB { get; private set; } = "B";

    public int? Imported { get; private set; }

    /// <summary>Monthly equivalent of the expenses active in the current month.</summary>
    public YearMonth Current { get; private set; }
    public decimal MonthlyTotal { get; private set; }
    public IReadOnlyList<(Account Account, decimal Amount)> MonthlyByAccount { get; private set; } = [];

    public async Task OnGetAsync()
    {
        if (TempData["Imported"] is int n) Imported = n;
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        Items = (await repo.LoadAsync()).Recurring.OrderBy(r => r.Label).ToList();
        Current = CurrentMonth.Resolve(null);
        var active = Items.Where(r => r.IsActiveIn(Current)).ToList();
        MonthlyTotal = active.Sum(r => r.MonthlyEquivalent);
        MonthlyByAccount = active.GroupBy(r => r.Account).OrderBy(g => g.Key)
            .Select(g => (g.Key, g.Sum(r => r.MonthlyEquivalent))).ToList();
        CategoryNames = (await repo.GetCategoriesAsync()).ToDictionary(c => c.Id, c => c.Name);
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        await repo.DeleteAsync<RecurringExpense>(id);
        return RedirectToPage();
    }
}
