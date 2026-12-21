using System.ComponentModel.DataAnnotations;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages.Exceptional;

public class IndexModel(BudgetRepository repo) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "month")] public string? MonthText { get; set; }
    // Read from the query string only: the add form posts its own "Account" field.
    [FromQuery(Name = "account")] public string? TabText { get; set; }

    /// <summary>The account whose expenses are listed (tab); Common by default.</summary>
    public Account Tab { get; private set; } = Core.Account.Common;
    public IReadOnlyList<AccountTab> Tabs { get; private set; } = [];

    [BindProperty, Display(Name = "Libellé")] public string Label { get; set; } = "";
    [BindProperty, Display(Name = "Catégorie")] public int CategoryId { get; set; }
    [BindProperty, Display(Name = "Montant")] public string Amount { get; set; } = "";

    [BindProperty] public string Account { get; set; } = nameof(Core.Account.Common);
    [BindProperty] public bool IsHousehold { get; set; }

    public string NameA { get; private set; } = "A";
    public string NameB { get; private set; } = "B";
    public YearMonth Month { get; private set; }
    public IReadOnlyList<Category> Categories { get; private set; } = [];
    public IReadOnlyList<ExceptionalExpense> Items { get; private set; } = [];
    public decimal Total => Items.Sum(i => i.Amount);

    public async Task OnGetAsync()
    {
        await InitAsync();
        CategoryId = Categories.FirstOrDefault()?.Id ?? 0;
        Account = Tab.ToString();
    }

    public async Task<IActionResult> OnPostAddAsync()
    {
        await InitAsync();
        ModelState.Clear();

        var label = (Label ?? "").Trim();
        if (label.Length == 0) ModelState.AddModelError(nameof(Label), "Le libellé est obligatoire.");
        if (Categories.All(c => c.Id != CategoryId)) ModelState.AddModelError(nameof(CategoryId), "La catégorie est invalide.");
        if (!MoneyParser.TryParse(Amount, out var amount) || amount <= 0)
            ModelState.AddModelError(nameof(Amount), "Le montant doit être supérieur à 0.");
        if (!AccountNames.TryParse(Account, out var account)) ModelState.AddModelError(nameof(Account), AccountNames.UnknownError);
        if (!ModelState.IsValid) return Page();

        await repo.AddAsync(new ExceptionalExpense { Month = Month, Label = label, CategoryId = CategoryId, Amount = amount,
            Account = account, IsHousehold = account != Core.Account.Common && IsHousehold });
        Flash.Set(TempData, $"Dépense « {label} » ajoutée.");
        return RedirectToPage(new { month = Month.ToString(), account = account.ToString() });
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        await repo.DeleteAsync<ExceptionalExpense>(id);
        Flash.Set(TempData, "Dépense supprimée.");
        var month = MonthParser.TryParse(MonthText, out var m) ? m : CurrentMonth();
        return RedirectToPage(new { month = month.ToString(), account = ParseTab(TabText).ToString() });
    }

    public string CategoryName(int id) => Categories.FirstOrDefault(c => c.Id == id)?.Name ?? "?";

    private static YearMonth CurrentMonth() => new(DateTime.Today.Year, DateTime.Today.Month);

    private static Account ParseTab(string? text) => AccountNames.TryParse(text, out var a) ? a : Core.Account.Common;

    private async Task InitAsync()
    {
        Month = MonthParser.TryParse(MonthText, out var m) ? m : CurrentMonth();
        Tab = ParseTab(TabText);
        Categories = await repo.GetCategoriesAsync();
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        var ofMonth = (await repo.LoadAsync()).Exceptional.Where(e => e.Month == Month).ToList();
        Tabs = new[] { Core.Account.Common, Core.Account.A, Core.Account.B }
            .Select(a => new AccountTab(a, AccountNames.Label(a, NameA, NameB),
                ofMonth.Count(e => e.Account == a), ofMonth.Where(e => e.Account == a).Sum(e => e.Amount)))
            .ToList();
        Items = ofMonth.Where(e => e.Account == Tab).OrderBy(e => e.Id).ToList();
    }
}
