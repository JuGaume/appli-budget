using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages.Actuals;

public class ActualRow
{
    public int CategoryId { get; set; }
    public string? Amount { get; set; }
}

public class IndexModel(BudgetRepository repo) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "month")] public string? MonthText { get; set; }
    [BindProperty] public List<ActualRow> Rows { get; set; } = [];

    public YearMonth Month { get; private set; }
    public string NameA { get; private set; } = "A";
    public string NameB { get; private set; } = "B";
    public IReadOnlyList<Category> Categories { get; private set; } = [];
    public IReadOnlyDictionary<int, decimal> Planned { get; private set; } = new Dictionary<int, decimal>();
    public decimal PlannedTotal => Planned.Values.Sum();
    /// <summary>Sum of the saved real amounts of the month; null when none is entered.</summary>
    public decimal? RealTotal { get; private set; }
    public IReadOnlyDictionary<int, decimal> Real { get; private set; } = new Dictionary<int, decimal>();

    /// <summary>Real minus planned, summed over the categories that have a real amount; null when none.</summary>
    public decimal? GapTotal => Real.Count == 0 ? null : Real.Sum(r => r.Value - Planned.GetValueOrDefault(r.Key));

    public async Task OnGetAsync()
    {
        var data = await InitAsync();
        Rows = Categories.Select(c => new ActualRow
        {
            CategoryId = c.Id,
            Amount = data.Actuals.FirstOrDefault(a => a.Month == Month && a.CategoryId == c.Id) is { } a
                ? MoneyParser.ToField(a.Amount) : "",
        }).ToList();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var data = await InitAsync();
        ModelState.Clear();

        var parsed = new Dictionary<int, decimal?>();
        foreach (var row in Rows)
        {
            if (Categories.All(c => c.Id != row.CategoryId)) continue;
            if (string.IsNullOrWhiteSpace(row.Amount)) { parsed[row.CategoryId] = null; continue; }
            if (MoneyParser.TryParse(row.Amount, out var v) && v >= 0) parsed[row.CategoryId] = v;
            else ModelState.AddModelError("", $"Le montant réel de « {CategoryName(row.CategoryId)} » doit être un nombre positif ou nul.");
        }
        if (!ModelState.IsValid) return Page();

        var existing = data.Actuals.Where(a => a.Month == Month).ToList();
        foreach (var (categoryId, value) in parsed)
        {
            var current = existing.FirstOrDefault(a => a.CategoryId == categoryId);
            if (value is null)
            {
                if (current is not null) await repo.DeleteAsync<CategoryActual>(current.Id);
            }
            else if (current is null)
                await repo.AddAsync(new CategoryActual { Month = Month, CategoryId = categoryId, Amount = value.Value });
            else
            {
                current.Amount = value.Value;
                await repo.UpdateAsync(current);
            }
        }
        Flash.Set(TempData, $"Totaux réels de {Fr.Month(Month)} enregistrés.");
        return RedirectToPage(new { month = Month.ToString() });
    }

    public string CategoryName(int id) => Categories.FirstOrDefault(c => c.Id == id)?.Name ?? "?";

    private async Task<BudgetData> InitAsync()
    {
        Month = MonthParser.TryParse(MonthText, out var m) ? m : new YearMonth(DateTime.Today.Year, DateTime.Today.Month);
        Categories = (await repo.GetCategoriesAsync()).OrderBy(c => c.Id).ToList();
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        var data = await repo.LoadAsync();
        // What a real amount replaces: the common account's recurring and exceptional expenses of the category.
        Planned = BudgetCalculator.ForMonth(data, Month).Lines.ToDictionary(l => l.CategoryId, l => l.Planned + l.Exceptional);
        var real = data.Actuals.Where(a => a.Month == Month).ToList();
        RealTotal = real.Count == 0 ? null : real.Sum(a => a.Amount);
        Real = real.GroupBy(a => a.CategoryId).ToDictionary(g => g.Key, g => g.Sum(a => a.Amount));
        return data;
    }
}
