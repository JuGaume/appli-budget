using System.ComponentModel.DataAnnotations;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages;

public class SetupModel(BudgetRepository repo) : PageModel
{
    [BindProperty, Display(Name = "Prénom de la première personne")]
    public string NameA { get; set; } = "";

    [BindProperty, Display(Name = "Prénom de la deuxième personne")]
    public string NameB { get; set; } = "";

    public async Task<IActionResult> OnGetAsync() =>
        (await repo.GetProfilesAsync()).Count >= 2 ? RedirectToPage("/Index") : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        if ((await repo.GetProfilesAsync()).Count >= 2) return RedirectToPage("/Index");
        if (!ProfileNames.Validate(ModelState, NameA, NameB, out var a, out var b)) return Page();

        await repo.SaveProfilesAsync(a, b);
        return RedirectToPage("/Index");
    }
}
