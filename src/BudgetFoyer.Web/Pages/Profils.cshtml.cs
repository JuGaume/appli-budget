using System.ComponentModel.DataAnnotations;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages;

public class ProfilsModel(BudgetRepository repo) : PageModel
{
    [BindProperty, Display(Name = "Prénom de la première personne")]
    public string NameA { get; set; } = "";

    [BindProperty, Display(Name = "Prénom de la deuxième personne")]
    public string NameB { get; set; } = "";

    public bool Saved { get; private set; }

    public async Task OnGetAsync()
    {
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        Saved = TempData.ContainsKey("Saved");
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ProfileNames.Validate(ModelState, NameA, NameB, out var a, out var b)) return Page();

        await repo.SaveProfilesAsync(a, b);
        TempData["Saved"] = true;
        return RedirectToPage();
    }
}
