using System.ComponentModel.DataAnnotations;
using BudgetFoyer.Data;
using BudgetFoyer.Web.Import;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages;

public class ProfilsModel(BudgetRepository repo) : PageModel
{
    [BindProperty, Display(Name = "Prénom de la première personne")]
    public string NameA { get; set; } = "";

    [BindProperty, Display(Name = "Prénom de la deuxième personne")]
    public string NameB { get; set; } = "";

    public async Task OnGetAsync()
    {
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
    }

    /// <summary>Downloads every piece of household data as an Excel workbook (not encrypted).</summary>
    public async Task<IActionResult> OnGetExportAsync()
    {
        var (a, b) = await MemberNames.LoadAsync(repo);
        var bytes = DataExport.Build(await repo.LoadAsync(), await repo.GetCategoriesAsync(), a, b);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            DataExport.FileName(DateOnly.FromDateTime(DateTime.Now)));
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ProfileNames.Validate(ModelState, NameA, NameB, out var a, out var b)) return Page();

        await repo.SaveProfilesAsync(a, b);
        Flash.Set(TempData, "Prénoms enregistrés.");
        return RedirectToPage();
    }
}
