using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages;

public class BilanModel(BudgetRepository repo) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "year")] public int? YearParam { get; set; }

    public int Year { get; private set; }
    public YearSummary Summary { get; private set; } = null!;
    public IReadOnlyList<Category> Categories { get; private set; } = [];
    public string NameA { get; private set; } = "";
    public string NameB { get; private set; } = "";

    public string CategoryName(int id) => Categories.FirstOrDefault(c => c.Id == id)?.Name ?? "?";

    /// <summary>"janvier à décembre 2026", or "janvier 2026" for a single month.</summary>
    public string PeriodLabel => Summary.Months.Count == 1
        ? Fr.Month(Summary.Months[0].Month)
        : $"{Fr.MonthName(Summary.Months[0].Month)} à {Fr.Month(Summary.Months[^1].Month)}";

    public async Task OnGetAsync()
    {
        var current = CurrentMonth.Resolve(null);
        Year = YearParam is >= 1900 and <= 2100 ? YearParam.Value : current.Year;
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        Categories = await repo.GetCategoriesAsync();
        Summary = YearCalculator.For(await repo.LoadAsync(), Year, current);
    }
}
