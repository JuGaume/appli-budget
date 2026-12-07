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

    public async Task OnGetAsync()
    {
        if (TempData["Imported"] is int n) Imported = n;
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        Items = (await repo.LoadAsync()).Recurring.OrderBy(r => r.Label).ToList();
        CategoryNames = (await repo.GetCategoriesAsync()).ToDictionary(c => c.Id, c => c.Name);
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        await repo.DeleteAsync<RecurringExpense>(id);
        return RedirectToPage();
    }
}
