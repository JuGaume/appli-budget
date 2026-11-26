using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BudgetFoyer.Web.Pages.Contributions;

public class IndexModel(BudgetRepository repo, UserManager<ApplicationUser> users) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "month")] public string? MonthText { get; set; }

    [BindProperty] public string PlannedA { get; set; } = "";
    [BindProperty] public string? ActualA { get; set; }
    [BindProperty] public string PlannedB { get; set; } = "";
    [BindProperty] public string? ActualB { get; set; }

    public YearMonth Month { get; private set; }
    public string NameA { get; private set; } = "A";
    public string NameB { get; private set; } = "B";

    public async Task OnGetAsync()
    {
        await InitAsync();
        var all = (await repo.LoadAsync()).Contributions;
        var a = all.FirstOrDefault(c => c.Member == Member.A && c.Month == Month);
        var b = all.FirstOrDefault(c => c.Member == Member.B && c.Month == Month);
        // Display-only prefill from the latest earlier month; nothing is saved until the form is submitted.
        PlannedA = MoneyParser.ToField(a?.Planned ?? LatestEarlierPlanned(all, Member.A));
        ActualA = a?.Actual is { } aa ? MoneyParser.ToField(aa) : "";
        PlannedB = MoneyParser.ToField(b?.Planned ?? LatestEarlierPlanned(all, Member.B));
        ActualB = b?.Actual is { } ba ? MoneyParser.ToField(ba) : "";
    }

    private decimal LatestEarlierPlanned(IEnumerable<Contribution> all, Member member) =>
        all.Where(c => c.Member == member && c.Month < Month)
           .OrderByDescending(c => c.Month)
           .Select(c => c.Planned)
           .FirstOrDefault();

    public async Task<IActionResult> OnPostAsync()
    {
        await InitAsync();
        ModelState.Clear();

        var okA = TryAmounts("A", PlannedA, ActualA, out var plannedA, out var actualA);
        var okB = TryAmounts("B", PlannedB, ActualB, out var plannedB, out var actualB);
        if (!okA || !okB) return Page();

        var existing = (await repo.LoadAsync()).Contributions.Where(c => c.Month == Month).ToList();
        await SaveAsync(existing, Member.A, plannedA, actualA);
        await SaveAsync(existing, Member.B, plannedB, actualB);
        return RedirectToPage(new { month = Month.ToString() });
    }

    private async Task SaveAsync(List<Contribution> existing, Member member, decimal planned, decimal? actual)
    {
        var row = existing.FirstOrDefault(c => c.Member == member);
        if (row is null)
            await repo.AddAsync(new Contribution { Member = member, Month = Month, Planned = planned, Actual = actual });
        else
        {
            row.Planned = planned;
            row.Actual = actual;
            await repo.UpdateAsync(row);
        }
    }

    private bool TryAmounts(string who, string? planned, string? actual, out decimal plannedValue, out decimal? actualValue)
    {
        actualValue = null;
        var ok = true;
        if (!MoneyParser.TryParse(planned, out plannedValue) || plannedValue < 0)
        {
            ModelState.AddModelError("Planned" + who, $"Le montant prévu de {(who == "A" ? NameA : NameB)} doit être un nombre positif ou nul.");
            ok = false;
        }
        if (!string.IsNullOrWhiteSpace(actual))
        {
            if (MoneyParser.TryParse(actual, out var parsed) && parsed >= 0) actualValue = parsed;
            else
            {
                ModelState.AddModelError("Actual" + who, $"Le montant réel de {(who == "A" ? NameA : NameB)} doit être un nombre positif ou nul.");
                ok = false;
            }
        }
        return ok;
    }

    private async Task InitAsync()
    {
        Month = CurrentMonth.Resolve(MonthText);
        (NameA, NameB) = await MemberNames.LoadAsync(users);
    }
}
