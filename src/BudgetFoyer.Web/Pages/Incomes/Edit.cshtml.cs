using System.ComponentModel.DataAnnotations;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages.Incomes;

public class EditModel(BudgetRepository repo) : PageModel
{
    [BindProperty(SupportsGet = true)] public int? Id { get; set; }

    [BindProperty, Display(Name = "Personne")] public Member Member { get; set; }
    [BindProperty, Display(Name = "Libellé")] public string Label { get; set; } = "";
    [BindProperty, Display(Name = "Montant net par mois")] public string Amount { get; set; } = "";
    [BindProperty, Display(Name = "Début")] public string Start { get; set; } = "";
    [BindProperty, Display(Name = "Fin (facultatif)")] public string? End { get; set; }

    public string NameA { get; private set; } = "A";
    public string NameB { get; private set; } = "B";

    public async Task<IActionResult> OnGetAsync(string? member = null)
    {
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        if (Id is null)
        {
            if (IndexModel.ParseMember(member) is { } m) Member = m;
            Start = new YearMonth(DateTime.Today.Year, DateTime.Today.Month).ToString();
            return Page();
        }
        var item = (await repo.LoadAsync()).Incomes.FirstOrDefault(i => i.Id == Id);
        if (item is null) return NotFound();
        Member = item.Member;
        Label = item.Label;
        Amount = MoneyParser.ToField(item.MonthlyAmount);
        Start = item.Start.ToString();
        End = item.End?.ToString();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        ModelState.Clear();

        var label = (Label ?? "").Trim();
        if (label.Length == 0) ModelState.AddModelError(nameof(Label), "Le libellé est obligatoire.");
        if (!Enum.IsDefined(Member)) ModelState.AddModelError(nameof(Member), "Le membre est invalide.");
        if (!MoneyParser.TryParse(Amount, out var amount) || amount <= 0)
            ModelState.AddModelError(nameof(Amount), "Le montant doit être supérieur à 0.");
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
        if (!ModelState.IsValid) return Page();

        var entity = new Income { Member = Member, Label = label, MonthlyAmount = amount, Start = start, End = end };
        if (Id is { } id)
        {
            if ((await repo.LoadAsync()).Incomes.All(i => i.Id != id)) return NotFound();
            entity.Id = id;
            await repo.UpdateAsync(entity);
        }
        else await repo.AddAsync(entity);
        Flash.Set(TempData, Id is null ? $"Revenu « {label} » ajouté." : $"Revenu « {label} » enregistré.");
        return RedirectToPage("Index", new { member = Member.ToString() });
    }
}
