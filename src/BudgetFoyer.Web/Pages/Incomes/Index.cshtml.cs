using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages.Incomes;

public class IndexModel(BudgetRepository repo, UserManager<ApplicationUser> users) : PageModel
{
    public IReadOnlyList<Income> Items { get; private set; } = [];

    public string NameA { get; private set; } = "A";
    public string NameB { get; private set; } = "B";

    public string NameOf(Member member) => member == Member.A ? NameA : NameB;

    public async Task OnGetAsync()
    {
        (NameA, NameB) = await MemberNames.LoadAsync(users);
        Items = (await repo.LoadAsync()).Incomes.OrderBy(i => i.Member).ThenBy(i => i.Label).ToList();
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        await repo.DeleteAsync<Income>(id);
        return RedirectToPage();
    }
}
