using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages;

public class ForecastModel(BudgetRepository repo) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "from")] public string? FromText { get; set; }

    public YearMonth From { get; private set; }
    public IReadOnlyList<ForecastRow> Rows { get; private set; } = [];

    public string NameA { get; private set; } = "";
    public string NameB { get; private set; } = "";

    public async Task OnGetAsync()
    {
        From = CurrentMonth.Resolve(FromText);
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        Rows = ForecastCalculator.Next12(await repo.LoadAsync(), From, CurrentMonth.Resolve(null));
    }
}
