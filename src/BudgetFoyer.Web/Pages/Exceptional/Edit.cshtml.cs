using System.ComponentModel.DataAnnotations;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages.Exceptional;

public class EditModel(BudgetRepository repo) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }

    [BindProperty, Display(Name = "Mois de la dépense")] public string Month { get; set; } = "";
    [BindProperty, Display(Name = "Libellé")] public string Label { get; set; } = "";
    [BindProperty, Display(Name = "Catégorie")] public int CategoryId { get; set; }
    [BindProperty, Display(Name = "Montant")] public string Amount { get; set; } = "";

    [BindProperty] public string Account { get; set; } = nameof(Core.Account.Common);
    [BindProperty] public bool IsHousehold { get; set; }

    public string NameA { get; private set; } = "A";
    public string NameB { get; private set; } = "B";
    public IReadOnlyList<Category> Categories { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        Categories = await repo.GetCategoriesAsync();
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        var item = (await repo.LoadAsync()).Exceptional.FirstOrDefault(e => e.Id == Id);
        if (item is null) return NotFound();
        Month = item.Month.ToString();
        Label = item.Label;
        Account = item.Account.ToString();
        IsHousehold = item.IsHousehold;
        CategoryId = item.CategoryId;
        Amount = MoneyParser.ToField(item.Amount);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        Categories = await repo.GetCategoriesAsync();
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        ModelState.Clear();
        if ((await repo.LoadAsync()).Exceptional.All(e => e.Id != Id)) return NotFound();

        var label = (Label ?? "").Trim();
        if (label.Length == 0) ModelState.AddModelError(nameof(Label), "Le libellé est obligatoire.");
        if (Categories.All(c => c.Id != CategoryId)) ModelState.AddModelError(nameof(CategoryId), "La catégorie est invalide.");
        if (!MoneyParser.TryParse(Amount, out var amount) || amount <= 0)
            ModelState.AddModelError(nameof(Amount), "Le montant doit être supérieur à 0.");
        if (!MonthParser.TryParse(Month, out var month)) ModelState.AddModelError(nameof(Month), "Le mois est invalide.");
        if (!AccountNames.TryParse(Account, out var account)) ModelState.AddModelError(nameof(Account), AccountNames.UnknownError);
        if (!ModelState.IsValid) return Page();

        await repo.UpdateAsync(new ExceptionalExpense { Id = Id, Month = month, Label = label, CategoryId = CategoryId, Amount = amount,
            Account = account, IsHousehold = account != Core.Account.Common && IsHousehold });
        Flash.Set(TempData, $"Dépense « {label} » enregistrée.");
        return RedirectToPage("Index", new { month = month.ToString(), account = account.ToString() });
    }
}
