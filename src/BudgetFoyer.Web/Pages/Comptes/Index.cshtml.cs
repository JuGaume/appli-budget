using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages.Comptes;

public record AccountMonthTab(Account Account, string Title, decimal? Closing);

public class IndexModel(BudgetRepository repo) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "account")] public string? AccountText { get; set; }
    [BindProperty(SupportsGet = true, Name = "month")] public string? MonthText { get; set; }

    [BindProperty] public string? OpeningMonth { get; set; }
    [BindProperty] public string? OpeningAmount { get; set; }

    public Account Account { get; private set; } = Account.Common;
    public YearMonth Month { get; private set; }
    public string NameA { get; private set; } = "A";
    public string NameB { get; private set; } = "B";
    public AccountMonth? Data { get; private set; }
    public YearMonth? NoOpeningSince { get; private set; }
    public string? Error { get; private set; }

    public IReadOnlyList<AccountMonthTab> Tabs { get; private set; } = [];

    public string MonthLabel => Fr.Month(Month);

    public bool IsFuture => Month > CurrentMonth.Resolve(null);

    public string Title => Account == Account.Common ? "Compte commun" : $"Compte de {AccountNames.Label(Account, NameA, NameB)}";

    public string Describe(AccountLine l)
    {
        string Name(Member? m) => m == Member.B ? NameB : NameA;
        return l.Kind switch
        {
            LineKind.Income or LineKind.Expense => l.Label ?? "",
            LineKind.Contribution => $"Contribution de {Name(l.Member)}",
            LineKind.Extra => $"Versement exceptionnel de {Name(l.Member)}",
            LineKind.CommonExpenses => "Dépenses du compte commun",
            LineKind.ReimbursementReceived => $"Remboursement reçu de {Name(l.Member)}",
            LineKind.ReimbursementPaid => $"Remboursement versé à {Name(l.Member)}",
            _ => "",
        };
    }

    private async Task<bool> InitAsync()
    {
        if (string.IsNullOrWhiteSpace(AccountText)) Account = Account.Common;
        else if (AccountNames.TryParse(AccountText, out var a)) Account = a;
        else return false;
        Month = CurrentMonth.Resolve(MonthText);
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        return true;
    }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await InitAsync()) return NotFound();
        var data = await repo.LoadAsync();
        Data = AccountCalculator.ForMonth(data, Account, Month, CurrentMonth.Resolve(null));
        SetNote(data);
        var opening = (data.Openings ?? []).Where(o => o.Account == Account).OrderByDescending(o => o.Month).FirstOrDefault();
        OpeningMonth = (opening?.Month ?? Month).ToString();
        OpeningAmount = opening is null ? "" : MoneyParser.ToField(opening.Balance);
        return Page();
    }

    public async Task<IActionResult> OnPostOpeningAsync()
    {
        if (!await InitAsync()) return NotFound();
        ModelState.Clear();
        if (!MonthParser.TryParse(OpeningMonth, out var month))
            Error = "Le mois n'est pas valide (format AAAA-MM).";
        else if (!MoneyParser.TryParse(OpeningAmount, out var amount))
            Error = "Le montant n'est pas valide.";
        else
        {
            await repo.SetOpeningAsync(Account, month, amount);
            Flash.Set(TempData, "Solde de départ enregistré.");
            return RedirectToPage(new { account = Account.ToString(), month = month.ToString() });
        }
        var data = await repo.LoadAsync();
        Data = AccountCalculator.ForMonth(data, Account, Month, CurrentMonth.Resolve(null));
        SetNote(data);
        return Page();
    }

    private void SetNote(BudgetData data)
    {
        var current = CurrentMonth.Resolve(null);
        Tabs = new[] { Account.Common, Account.A, Account.B }
            .Select(a => new AccountMonthTab(a,
                a == Account.Common ? "Commun" : AccountNames.Label(a, NameA, NameB),
                AccountCalculator.ForMonth(data, a, Month, current)?.Closing))
            .ToList();
        NoOpeningSince = AccountCalculator.HasOpening(data, Account) ? null : AccountCalculator.StartOf(data, Account, CurrentMonth.Resolve(null));
    }

    public string NoOpeningNote => NoOpeningSince is { } m
        ? $"Solde calculé à partir de 0 depuis {new DateTime(m.Year, m.Month, 1).ToString("MMMM yyyy", Fr.Culture)} — saisissez un solde de départ pour un solde exact."
        : "";
}
