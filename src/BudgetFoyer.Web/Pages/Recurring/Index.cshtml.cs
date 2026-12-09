using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages.Recurring;

public record AccountTab(Account Account, string Title, int Count, decimal MonthlyTotal);

public class IndexModel(BudgetRepository repo) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "account")] public string? AccountText { get; set; }

    /// <summary>The account whose expenses are listed (tab); Common by default.</summary>
    public Account Tab { get; private set; } = Account.Common;
    public IReadOnlyList<AccountTab> Tabs { get; private set; } = [];
    public IReadOnlyList<RecurringExpense> Items { get; private set; } = [];
    public IReadOnlyDictionary<int, string> CategoryNames { get; private set; } = new Dictionary<int, string>();

    public string NameA { get; private set; } = "A";
    public string NameB { get; private set; } = "B";

    public int? Imported { get; private set; }

    /// <summary>Monthly equivalent of the tab's expenses active in the current month.</summary>
    public YearMonth Current { get; private set; }
    public decimal MonthlyTotal { get; private set; }

    public async Task OnGetAsync()
    {
        if (TempData["Imported"] is int n) Imported = n;
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        Tab = AccountNames.TryParse(AccountText, out var tab) ? tab : Account.Common;
        Current = CurrentMonth.Resolve(null);

        var all = (await repo.LoadAsync()).Recurring;
        decimal Monthly(Account a) => all.Where(r => r.Account == a && r.IsActiveIn(Current)).Sum(r => r.MonthlyEquivalent);
        Tabs = new[] { Account.Common, Account.A, Account.B }
            .Select(a => new AccountTab(a, a == Account.Common ? "Commun" : AccountNames.Label(a, NameA, NameB),
                all.Count(r => r.Account == a), Monthly(a)))
            .ToList();

        Items = all.Where(r => r.Account == Tab).OrderBy(r => r.Label).ToList();
        MonthlyTotal = Monthly(Tab);
        CategoryNames = (await repo.GetCategoriesAsync()).ToDictionary(c => c.Id, c => c.Name);
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        await repo.DeleteAsync<RecurringExpense>(id);
        return RedirectToPage(new { account = AccountNames.TryParse(AccountText, out var a) ? a.ToString() : null });
    }
}
