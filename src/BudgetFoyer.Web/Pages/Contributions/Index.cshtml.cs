using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BudgetFoyer.Web.Pages.Contributions;

public class IndexModel(BudgetRepository repo) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "month")] public string? MonthText { get; set; }

    [BindProperty] public string PlannedA { get; set; } = "";
    [BindProperty] public string? ActualA { get; set; }
    [BindProperty] public string PlannedB { get; set; } = "";
    [BindProperty] public string? ActualB { get; set; }
    [BindProperty] public string? ExtraA { get; set; }
    [BindProperty] public string? ExtraB { get; set; }

    public YearMonth Month { get; private set; }
    public string NameA { get; private set; } = "A";
    public string NameB { get; private set; } = "B";
    public CommonCoverage Coverage { get; private set; } = null!;

    /// <summary>Sum of the two fields as displayed; null when a field is not a valid amount (or both are empty).</summary>
    public static decimal? SumOf(string? a, string? b)
    {
        decimal total = 0m;
        var any = false;
        foreach (var text in new[] { a, b })
        {
            if (string.IsNullOrWhiteSpace(text)) continue;
            if (!MoneyParser.TryParse(text, out var v)) return null;
            total += v;
            any = true;
        }
        return any ? total : null;
    }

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
        ExtraA = a is { Extra: not 0m } ? MoneyParser.ToField(a.Extra) : "";
        ExtraB = b is { Extra: not 0m } ? MoneyParser.ToField(b.Extra) : "";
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
        var extraOkA = TryExtra("A", ExtraA, out var extraA);
        var extraOkB = TryExtra("B", ExtraB, out var extraB);
        if (!okA || !okB || !extraOkA || !extraOkB) return Page();

        var existing = (await repo.LoadAsync()).Contributions.Where(c => c.Month == Month).ToList();
        await SaveAsync(existing, Member.A, plannedA, actualA, extraA);
        await SaveAsync(existing, Member.B, plannedB, actualB, extraB);
        Flash.Set(TempData, $"Contributions de {Fr.Month(Month)} enregistrées.");
        return RedirectToPage(new { month = Month.ToString() });
    }

    private async Task SaveAsync(List<Contribution> existing, Member member, decimal planned, decimal? actual, decimal extra)
    {
        var row = existing.FirstOrDefault(c => c.Member == member);
        if (row is null)
            await repo.AddAsync(new Contribution { Member = member, Month = Month, Planned = planned, Actual = actual, Extra = extra });
        else
        {
            row.Planned = planned;
            row.Actual = actual;
            row.Extra = extra;
            await repo.UpdateAsync(row);
        }
    }

    private bool TryExtra(string who, string? text, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (MoneyParser.TryParse(text, out value) && value >= 0) return true;
        value = 0m;
        ModelState.AddModelError("Extra" + who, $"Le versement exceptionnel de {(who == "A" ? NameA : NameB)} doit être un nombre positif ou nul.");
        return false;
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
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        Coverage = CommonCoverage.For(await repo.LoadAsync(), Month, CurrentMonth.Resolve(null));
    }
}

/// <summary>
/// How the month's contributions (effective amounts plus extras, as saved) compare with the common account's
/// expenses, and the equal amount each member would pay to cover them (rounded up to the cent).
/// </summary>
public record CommonCoverage(decimal CommonExpenses, decimal Contributions, decimal NeededEach)
{
    public decimal Gap => CommonExpenses - Contributions;

    public static CommonCoverage For(BudgetData data, YearMonth month, YearMonth current)
    {
        var common = BudgetCalculator.ForMonth(data, month).CommonExpenses;
        var contributions = new[] { Member.A, Member.B }
            .Select(m => ContributionResolver.Resolve(data.Contributions, m, month, current))
            .Sum(r => r.Effective + r.Extra);
        var each = Math.Ceiling(Math.Max(common, 0m) * 100m / 2m) / 100m;
        return new CommonCoverage(common, contributions, each);
    }
}
