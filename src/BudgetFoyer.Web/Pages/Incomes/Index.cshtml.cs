using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages.Incomes;

public class IndexModel(BudgetRepository repo) : PageModel
{
    public IReadOnlyList<Income> Items { get; private set; } = [];

    public async Task OnGetAsync() =>
        Items = (await repo.LoadAsync()).Incomes.OrderBy(i => i.Member).ThenBy(i => i.Label).ToList();

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        await repo.DeleteAsync<Income>(id);
        return RedirectToPage();
    }
}
