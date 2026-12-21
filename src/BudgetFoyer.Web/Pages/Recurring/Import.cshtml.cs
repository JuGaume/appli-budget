using BudgetFoyer.Core;
using BudgetFoyer.Data;
using BudgetFoyer.Web.Import;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages.Recurring;

public class ImportModel(BudgetRepository repo) : PageModel
{
    public const long MaxBytes = 1_048_576;
    public const string FileMessage = "Choisissez un fichier Excel de 1 Mo au plus.";
    public const string TemplateFileName = "modele-depenses-habituelles.xlsx";

    [BindProperty] public IFormFile? Upload { get; set; }
    [BindProperty] public string? FileBase64 { get; set; }

    public IReadOnlyList<string> Errors { get; private set; } = [];
    /// <summary>File-level problem (unreadable file, wrong template, size...): shown without the per-line heading.</summary>
    public string? FileError { get; private set; }
    public IReadOnlyList<PreviewRow> Preview { get; private set; } = [];
    public string PreviewFile { get; private set; } = "";
    public IReadOnlyDictionary<int, string> CategoryNames { get; private set; } = new Dictionary<int, string>();
    public string NameA { get; private set; } = "A";
    public string NameB { get; private set; } = "B";

    public record PreviewRow(RecurringExpense Item, bool Exists);

    public void OnGet() { }

    public async Task<IActionResult> OnGetTemplateAsync()
    {
        var (a, b) = await MemberNames.LoadAsync(repo);
        var bytes = RecurringTemplate.Build(await repo.GetCategoriesAsync(), a, b);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", TemplateFileName);
    }

    public async Task<IActionResult> OnPostCheckAsync()
    {
        if (Upload is null || Upload.Length == 0 || Upload.Length > MaxBytes)
        {
            FileError = FileMessage;
            return Page();
        }
        byte[] bytes;
        using (var ms = new MemoryStream())
        {
            await Upload.CopyToAsync(ms);
            bytes = ms.ToArray();
        }
        return await ShowAsync(bytes);
    }

    public async Task<IActionResult> OnPostConfirmAsync()
    {
        var bytes = Decode(FileBase64);
        if (bytes is null || bytes.Length == 0 || bytes.Length > MaxBytes)
        {
            FileError = FileMessage;
            return Page();
        }
        var (a, b) = await MemberNames.LoadAsync(repo);
        var result = ReadFile(bytes, await repo.GetCategoriesAsync(), a, b);
        if (!result.Ok || result.Rows.Count == 0)
        {
            SetFailure(result);
            return Page();
        }
        var existing = (await repo.LoadAsync()).Recurring.Select(r => r.Label.Trim().ToLowerInvariant()).ToHashSet();
        if (result.Rows.All(r => existing.Contains(r.Label.Trim().ToLowerInvariant())))
        {
            FileError = "Ces dépenses semblent déjà importées — rien n'a été ajouté.";
            return Page();
        }
        await repo.AddRangeAsync(result.Rows);
        Flash.Set(TempData, result.Rows.Count == 1 ? "1 dépense importée." : $"{result.Rows.Count} dépenses importées.");
        return RedirectToPage("Index");
    }

    private async Task<IActionResult> ShowAsync(byte[] bytes)
    {
        var categories = await repo.GetCategoriesAsync();
        (NameA, NameB) = await MemberNames.LoadAsync(repo);
        var result = ReadFile(bytes, categories, NameA, NameB);
        if (!result.Ok || result.Rows.Count == 0)
        {
            SetFailure(result);
            return Page();
        }
        CategoryNames = categories.ToDictionary(c => c.Id, c => c.Name);
        var existing = (await repo.LoadAsync()).Recurring.Select(r => r.Label.Trim().ToLowerInvariant()).ToHashSet();
        Preview = result.Rows.Select(r => new PreviewRow(r, existing.Contains(r.Label.Trim().ToLowerInvariant()))).ToList();
        PreviewFile = Convert.ToBase64String(bytes);
        return Page();
    }

    private void SetFailure(ImportResult result)
    {
        if (result.Ok) FileError = "Le fichier ne contient aucune dépense.";
        else if (result.IsFileLevel) FileError = result.Errors[0];
        else Errors = result.Errors;
    }

    private static ImportResult ReadFile(byte[] bytes, IReadOnlyList<Category> categories, string a, string b)
    {
        using var ms = new MemoryStream(bytes);
        return RecurringImportReader.Read(ms, categories, a, b);
    }

    private static byte[]? Decode(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        try { return Convert.FromBase64String(text); }
        catch (FormatException) { return null; }
    }
}
