using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages.Incomes;

public class IndexModel(BudgetRepository repo) : PageModel
{
    [FromQuery(Name = "member")] public string? TabText { get; set; }

    /// <summary>The person whose incomes are listed (tab); A by default.</summary>
    public Member Tab { get; private set; } = Member.A;
    public IReadOnlyList<AccountTab> Tabs { get; private set; } = [];
    public IReadOnlyList<Income> Items { get; private set; } = [];
    public YearMonth Current { get; private set; }
    public decimal MonthlyTotal { get; private set; }

    public string NameA { get; private set; } = "A";
    public string NameB { get; private set; } = "B";

    public string NameOf(Member member) => member == Member.A ? NameA : NameB;

    /// <summary>Parses "A"/"B" (any case); anything else gives null.</summary>
    public static Member? ParseMember(string? text) =>
        text is not null && !int.TryParse(text, out _) && Enum.TryParse<Member>(text.Trim(), ignoreCase: true, out var m) && Enum.IsDefined(m)
            ? m : null;

    public async Task OnGetAsync()
    {
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        Tab = ParseMember(TabText) ?? Member.A;
        Current = CurrentMonth.Resolve(null);
        var all = (await repo.LoadAsync()).Incomes;
        decimal Monthly(Member m) => all.Where(i => i.Member == m && i.IsActiveIn(Current)).Sum(i => i.MonthlyAmount);
        Tabs = new[] { Member.A, Member.B }
            .Select(m => new AccountTab(m == Member.A ? Account.A : Account.B, NameOf(m), all.Count(i => i.Member == m), Monthly(m)))
            .ToList();
        Items = all.Where(i => i.Member == Tab).OrderBy(i => i.Label).ToList();
        MonthlyTotal = Monthly(Tab);
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        await repo.DeleteAsync<Income>(id);
        Flash.Set(TempData, "Revenu supprimé.");
        return RedirectToPage(new { member = (ParseMember(TabText) ?? Member.A).ToString() });
    }
}
