using System.ComponentModel.DataAnnotations;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages.Recurring;

public class EditModel(BudgetRepository repo) : PageModel
{
    [BindProperty(SupportsGet = true)] public int? Id { get; set; }

    [BindProperty, Display(Name = "Libellé")] public string Label { get; set; } = "";
    [BindProperty, Display(Name = "Catégorie")] public int CategoryId { get; set; }
    [BindProperty, Display(Name = "Montant à chaque échéance")] public string Amount { get; set; } = "";
    [BindProperty, Display(Name = "Période")] public int PeriodMonths { get; set; } = 1;
    [BindProperty, Display(Name = "Début")] public string Start { get; set; } = "";
    [BindProperty, Display(Name = "Fin (facultatif)")] public string? End { get; set; }

    [BindProperty] public string Account { get; set; } = nameof(Core.Account.Common);
    [BindProperty] public bool IsHousehold { get; set; }

    public string NameA { get; private set; } = "A";
    public string NameB { get; private set; } = "B";
    public IReadOnlyList<Category> Categories { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(string? account = null)
    {
        Categories = await repo.GetCategoriesAsync();
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        if (Id is null)
        {
            if (AccountNames.TryParse(account, out var tab)) Account = tab.ToString();
            Start = new YearMonth(DateTime.Today.Year, DateTime.Today.Month).ToString();
            CategoryId = Categories.FirstOrDefault()?.Id ?? 0;
            return Page();
        }
        var item = (await repo.LoadAsync()).Recurring.FirstOrDefault(r => r.Id == Id);
        if (item is null) return NotFound();
        Label = item.Label;
        Account = item.Account.ToString();
        IsHousehold = item.IsHousehold;
        CategoryId = item.CategoryId;
        Amount = MoneyParser.ToField(item.Amount);
        PeriodMonths = item.PeriodMonths;
        Start = item.Start.ToString();
        End = item.End?.ToString();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        Categories = await repo.GetCategoriesAsync();
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        ModelState.Clear();

        var label = (Label ?? "").Trim();
        if (label.Length == 0) ModelState.AddModelError(nameof(Label), "Le libellé est obligatoire.");
        if (Categories.All(c => c.Id != CategoryId)) ModelState.AddModelError(nameof(CategoryId), "La catégorie est invalide.");
        if (!MoneyParser.TryParse(Amount, out var amount) || amount <= 0)
            ModelState.AddModelError(nameof(Amount), "Le montant doit être supérieur à 0.");
        if (!Fr.Periods.Contains(PeriodMonths))
            ModelState.AddModelError(nameof(PeriodMonths), "La période doit être mensuelle, trimestrielle ou annuelle.");
        var hasStart = MonthParser.TryParse(Start, out var start);
        if (!hasStart) ModelState.AddModelError(nameof(Start), "Le mois de début est invalide.");
        YearMonth? end = null;
        if (!string.IsNullOrWhiteSpace(End))
        {
            if (MonthParser.TryParse(End, out var e)) end = e;
            else ModelState.AddModelError(nameof(End), "Le mois de fin est invalide.");
        }
        if (hasStart && end is { } endValue && endValue < start)
            ModelState.AddModelError(nameof(End), "La fin doit être postérieure ou égale au début.");
        if (!AccountNames.TryParse(Account, out var account)) ModelState.AddModelError(nameof(Account), AccountNames.UnknownError);
        if (!ModelState.IsValid) return Page();

        var entity = new RecurringExpense
        {
            Label = label, CategoryId = CategoryId, Amount = amount,
            PeriodMonths = PeriodMonths, Start = start, End = end,
            Account = account, IsHousehold = account != Core.Account.Common && IsHousehold,
        };
        if (Id is { } id)
        {
            if ((await repo.LoadAsync()).Recurring.All(r => r.Id != id)) return NotFound();
            entity.Id = id;
            await repo.UpdateAsync(entity);
        }
        else await repo.AddAsync(entity);
        Flash.Set(TempData, Id is null ? $"Dépense « {label} » ajoutée." : $"Dépense « {label} » enregistrée.");
        return RedirectToPage("Index", new { account = account.ToString() });
    }
}
