using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages.Categories;

public record CategoryRow(Category Category, int Usage);

public class IndexModel(BudgetRepository repo) : PageModel
{
    public const int MaxNameLength = 50;

    public IReadOnlyList<CategoryRow> Rows { get; private set; } = [];
    public string? Error { get; private set; }

    [BindProperty] public string? NewName { get; set; }
    [BindProperty] public int Id { get; set; }
    [BindProperty] public string? Name { get; set; }
    [BindProperty] public int? MoveTo { get; set; }

    public async Task OnGetAsync() => await LoadAsync();

    public async Task<IActionResult> OnPostAddAsync()
    {
        var categories = await repo.GetCategoriesAsync();
        if (!TryName(NewName, categories, exceptId: null, out var name)) return await PageAsync();
        await repo.AddAsync(new Category { Name = name });
        Flash.Set(TempData, $"Catégorie « {name} » ajoutée.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRenameAsync()
    {
        var categories = await repo.GetCategoriesAsync();
        if (categories.All(c => c.Id != Id)) return RedirectToPage();
        if (!TryName(Name, categories, exceptId: Id, out var name)) return await PageAsync();
        await repo.RenameCategoryAsync(Id, name);
        Flash.Set(TempData, $"Catégorie renommée en « {name} ».");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteAsync()
    {
        var categories = await repo.GetCategoriesAsync();
        var cat = categories.FirstOrDefault(c => c.Id == Id);
        if (cat is null) return RedirectToPage();
        if (categories.Count == 1)
        {
            Error = "Il faut garder au moins une catégorie.";
            return await PageAsync();
        }

        var usage = await repo.CategoryUsageAsync(Id);
        if (usage > 0 && (MoveTo is not { } to || to == Id || categories.All(c => c.Id != to)))
        {
            Error = $"« {cat.Name} » est utilisée par {usage} saisie{(usage > 1 ? "s" : "")}. Choisissez la catégorie qui les recevra avant de la supprimer.";
            return await PageAsync();
        }

        await repo.DeleteCategoryAsync(Id, usage > 0 ? MoveTo : null);
        Flash.Set(TempData, $"Catégorie « {cat.Name} » supprimée.");
        return RedirectToPage();
    }

    private bool TryName(string? raw, IReadOnlyList<Category> categories, int? exceptId, out string name)
    {
        var n = (raw ?? "").Trim();
        name = n;
        if (n.Length == 0) Error = "Le nom de la catégorie est obligatoire.";
        else if (n.Length > MaxNameLength) Error = $"Le nom ne doit pas dépasser {MaxNameLength} caractères.";
        else if (categories.Any(c => c.Id != exceptId && string.Equals(c.Name, n, StringComparison.OrdinalIgnoreCase)))
            Error = $"Une catégorie « {n} » existe déjà.";
        return Error is null;
    }

    private async Task<IActionResult> PageAsync()
    {
        await LoadAsync();
        return Page();
    }

    private async Task LoadAsync()
    {
        var rows = new List<CategoryRow>();
        foreach (var c in (await repo.GetCategoriesAsync()).OrderBy(c => c.Name, StringComparer.Create(Fr.Culture, true)))
            rows.Add(new CategoryRow(c, await repo.CategoryUsageAsync(c.Id)));
        Rows = rows;
    }
}
