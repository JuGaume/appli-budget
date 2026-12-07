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

    public bool NoOpeningCommon { get; private set; }
    public bool NoOpeningA { get; private set; }
    public bool NoOpeningB { get; private set; }

    public bool AnyNoOpening =>
        (NoOpeningCommon && Rows.Any(r => r.BalanceCommon is not null))
        || (NoOpeningA && Rows.Any(r => r.BalanceA is not null))
        || (NoOpeningB && Rows.Any(r => r.BalanceB is not null));

    public async Task OnGetAsync()
    {
        From = CurrentMonth.Resolve(FromText);
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        var data = await repo.LoadAsync();
        NoOpeningCommon = !AccountCalculator.HasOpening(data, Account.Common);
        NoOpeningA = !AccountCalculator.HasOpening(data, Account.A);
        NoOpeningB = !AccountCalculator.HasOpening(data, Account.B);
        Rows = ForecastCalculator.Next12(data, From, CurrentMonth.Resolve(null));
    }
}
