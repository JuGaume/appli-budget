# Import Excel des dépenses habituelles — plan de construction

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Downloadable `.xlsx` template for recurring expenses and an all-or-nothing import of the filled file, with per-line French errors and a confirmation step.

**Architecture:** One self-contained, unit-testable class pair in `src/BudgetFoyer.Web/Import/` (template writer + reader, both using ClosedXML) that turns a stream into validated `RecurringExpense` objects or a list of errors. One new Razor Page `Recurring/Import` orchestrates upload → preview → confirm; the repository gains a single-transaction bulk add.

**Tech Stack:** .NET 10, Razor Pages, EF Core SQLite, ClosedXML, xUnit + WebApplicationFactory.

**Spec:** `docs/superpowers/specs/2026-12-07-import-excel-design.md`

## Global Constraints

- `net10.0`, Nullable, `TreatWarningsAsErrors` (a NuGet vulnerability warning on ClosedXML or its dependencies also breaks the build: pick a version without one).
- Only new dependency: **ClosedXML** (latest stable, 0.105.x at time of writing), added to `BudgetFoyer.Web` with `dotnet add package`.
- Everything local: no network call, uploaded file never written outside memory.
- Same rules as the manual form (`Recurring/Edit.cshtml.cs`): label required (trimmed), category must exist, amount > 0 with ≤ 2 decimals, period ∈ {1, 3, 12}, start required, end optional and ≥ start, `IsHousehold` forced false when account is Common.
- Exact header row (French): `Libellé | Catégorie | Montant | Période | Début | Fin | Compte | Dépense du foyer`.
- List values: Période = `Mensuelle` / `Trimestrielle` / `Annuelle` (from `Fr.PeriodLabel`); Compte = `Commun` / display name A / display name B (from `AccountNames.Label`); Dépense du foyer = `Oui` / `Non`. Matching is case-insensitive and trims spaces.
- Limits: file ≤ 1 Mo, ≤ 500 data rows. All UI text in French. Identifiers in English.

## Review Focus

1. **Dates typed or formatted differently** — a real Excel date cell (e.g. 01/01/2026 shown as `01/2026`), the text `01/2026`, or `2026-01` must all read as January 2026. → Task 1 `Read_AcceptsDateCellAndBothTextFormats`.
2. **Amount as a number with a currency format, or as text `12,50`** must read as 12.50; `12,505` rejected. → Task 1 `Read_AmountNumberOrFrenchText`.
3. **A file that is not the template** (wrong headers, a `.csv` renamed, a corrupted file) gives the French "Ce fichier ne suit pas le modèle…" / "Fichier illisible" message, never a 500. → Task 1 `Read_WrongHeaders`, `Read_NotAnExcelFile`; Task 2 `Upload_NotExcel_ShowsMessage`.
4. **One bad line among many** → nothing saved, every bad line listed with its Excel row number (header is row 1). → Task 1 `Read_ReportsAllErrorsWithRowNumbers`; Task 2 `Upload_WithErrors_SavesNothing`.
5. **Confirm after the data changed** (e.g. a category was renamed between preview and confirm) → confirm re-validates and shows errors instead of saving. → Task 2 `Confirm_Revalidates`.

---

### Task 1: Template writer, reader and bulk add

**Files:**
- Modify: `src/BudgetFoyer.Web/BudgetFoyer.Web.csproj` (ClosedXML)
- Create: `src/BudgetFoyer.Web/Import/RecurringTemplate.cs`, `src/BudgetFoyer.Web/Import/RecurringImportReader.cs`
- Modify: `src/BudgetFoyer.Data/BudgetRepository.cs`
- Test: `tests/BudgetFoyer.Tests/RecurringImportTests.cs`, `tests/BudgetFoyer.Tests/BudgetRepositoryTests.cs`

**Interfaces:**
- Produces:
```csharp
namespace BudgetFoyer.Web.Import;
public static class RecurringTemplate
{
    public static readonly string[] Headers = ["Libellé", "Catégorie", "Montant", "Période", "Début", "Fin", "Compte", "Dépense du foyer"];
    public static byte[] Build(IReadOnlyList<Category> categories, string nameA, string nameB);
}
public record ImportResult(IReadOnlyList<RecurringExpense> Rows, IReadOnlyList<string> Errors) { public bool Ok => Errors.Count == 0; }
public static class RecurringImportReader
{
    public const int MaxRows = 500;
    public static ImportResult Read(Stream xlsx, IReadOnlyList<Category> categories, string nameA, string nameB);
}
```
- `BudgetRepository.AddRangeAsync(IEnumerable<RecurringExpense> items)` — one `SaveChangesAsync` (single transaction), then `ChangeTracker.Clear()`.

Template: sheet `Dépenses habituelles` with the headers in row 1 (bold, frozen), one example row in row 2 (`Prêt immobilier` category, 950, Mensuelle, first month of the current year, empty end, Commun, Non) — the example is an ordinary row; data validation lists on columns B, D, G, H for rows 2–501 pointing at a hidden sheet `Listes`; columns E and F formatted `mm/yyyy`, C formatted `#,##0.00`.

Reader rules: headers in row 1 must equal `Headers` (trim, case-insensitive) else single error `Ce fichier ne suit pas le modèle. Téléchargez le modèle et recopiez-y vos données.`; unreadable stream → single error `Fichier illisible : envoyez un fichier Excel (.xlsx) créé à partir du modèle.`; fully empty rows skipped; more than `MaxRows` non-empty rows → single error `Le fichier contient plus de 500 lignes.`; otherwise every invalid cell yields `Ligne {row} : {problème}` (row = Excel row number) and `Rows` is empty when any error exists. Month cells: DateTime cell → its year/month; text `mm/aaaa` or `aaaa-mm` → that month. Amount: numeric cell (rounded check: reject if more than 2 decimals) or text through `MoneyParser.TryParse`.

- [ ] **Step 1: Write the failing tests** (build each test file in memory with ClosedXML, starting from `RecurringTemplate.Build` and overwriting row 2+):
```csharp
[Fact] public void Template_HasHeadersListsAndExampleRow()      // reopen Build() output: row 1 == Headers; sheet "Listes" hidden; B2 has a list validation; A2 non-empty
[Fact] public void Read_TemplateExampleRow_IsOneValidExpense()  // Build() then Read() → 1 row, Account Common, PeriodMonths 1, Amount 950
[Fact] public void Read_FullRow_MapsEveryColumn()               // "Nounou", Nounou, 1800, Trimestrielle, 01/2026, 12/2026, "Bob", Oui → B, IsHousehold true, PeriodMonths 3, End 2026-12
[Fact] public void Read_CommonForcesNotHousehold()              // Compte Commun + Oui → IsHousehold false
[Fact] public void Read_AcceptsDateCellAndBothTextFormats()     // DateTime(2026,1,15) / "01/2026" / "2026-01" → 2026-01
[Fact] public void Read_AmountNumberOrFrenchText()              // 12.5 numeric / "12,50" → 12.50; "12,505" → error on that row
[Fact] public void Read_ReportsAllErrorsWithRowNumbers()        // rows 2 ok, 3 unknown category "Couses", 5 end < start → Errors == ["Ligne 3 : …Couses…", "Ligne 5 : …"], Rows empty
[Fact] public void Read_SkipsEmptyRows()
[Fact] public void Read_WrongHeaders()                          // swap two headers → the "ne suit pas le modèle" message
[Fact] public void Read_NotAnExcelFile()                        // bytes of "a;b;c" → "Fichier illisible…"
[Fact] public void Read_TooManyRows()                           // 501 filled rows → the 500-lines message
[Fact] public void Read_CaseAndSpacesInListValues()             // " mensuelle ", "commun", "oui" accepted
```
In `BudgetRepositoryTests.cs`: `AddRange_SavesAllInOneCall` (3 items → 3 rows).

- [ ] **Step 2: Run** `dotnet test --filter "FullyQualifiedName~RecurringImportTests|FullyQualifiedName~AddRange"` — Expected: build errors.
- [ ] **Step 3: Add ClosedXML** (`dotnet add src/BudgetFoyer.Web package ClosedXML`) and **implement** the two classes and `AddRangeAsync`. Error texts for cells, one per problem: `Ligne N : le libellé est obligatoire.`, `… : catégorie inconnue « X ».`, `… : le montant doit être un nombre supérieur à 0 avec 2 décimales au plus.`, `… : période inconnue « X » (Mensuelle, Trimestrielle ou Annuelle).`, `… : le mois de début est invalide.`, `… : le mois de fin est invalide.`, `… : la fin doit être postérieure ou égale au début.`, `… : compte inconnu « X ».`, `… : « Dépense du foyer » doit valoir Oui ou Non.`
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass, no warnings.
- [ ] **Step 5: Commit** `git add -A src tests && git commit -m "feat: Excel template and reader for recurring expenses"`

---

### Task 2: Import page

**Files:**
- Create: `src/BudgetFoyer.Web/Pages/Recurring/Import.cshtml(.cs)`
- Modify: `src/BudgetFoyer.Web/Pages/Recurring/Index.cshtml(.cs)`
- Test: `tests/BudgetFoyer.Tests/RecurringImportPageTests.cs`

**Interfaces:**
- Consumes: Task 1 (`RecurringTemplate.Build`, `RecurringImportReader.Read`, `ImportResult`, `AddRangeAsync`); `MemberNames.LoadAsync`, `Fr.Money`, `Fr.PeriodLabel`, `AccountNames.Label`.
- Routes:
  - `GET /Recurring/Import?handler=Template` → file `modele-depenses-habituelles.xlsx`, content type `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet`.
  - `GET /Recurring/Import` → upload form (`<input type="file" accept=".xlsx">`, button « Vérifier le fichier ») + link « Télécharger le modèle ».
  - `POST /Recurring/Import` (handler `Check`, multipart) → errors list (title « Le fichier contient des erreurs — rien n'a été importé ») or preview table (Libellé, Catégorie, Montant, Période, Début, Fin, Compte, Foyer, plus « déjà présente » when a recurring expense with the same label, case-insensitive, already exists) and button « Importer N dépenses ».
  - `POST /Recurring/Import` (handler `Confirm`) → re-reads, re-validates, `AddRangeAsync`, redirect to `/Recurring` with TempData message « N dépenses importées. » shown on the list.
- Carrying the file to confirm (ruling): the preview form holds the uploaded bytes base64-encoded in a hidden field; confirm decodes and runs `Read` again. Upload > 1 Mo (1 048 576 bytes) or no file → « Choisissez un fichier Excel de 1 Mo au plus. »
- Recurring list page: two buttons next to « Ajouter » — « Télécharger le modèle Excel » and « Importer depuis Excel ».

- [ ] **Step 1: Write the failing tests** (multipart posts via `MultipartFormDataContent` with the antiforgery token from the GET page, following `TestWebFactory.PostFormAsync`):
```csharp
[Fact] public async Task Template_DownloadsXlsxWithNames()      // content type as above; reopen with ClosedXML: Listes contains "Alice" and "Bob"
[Fact] public async Task Upload_Valid_ShowsPreviewAndSavesNothing() // 2 rows → "Importer 2 dépenses"; DB recurring count unchanged
[Fact] public async Task Confirm_SavesAllAndRedirects()         // → 302 to /Recurring; list shows both labels and "2 dépenses importées."
[Fact] public async Task Upload_WithErrors_SavesNothing()       // body contains "Ligne 3 :"; no confirm button; count unchanged
[Fact] public async Task Upload_NotExcel_ShowsMessage()         // "Fichier illisible", status 200
[Fact] public async Task Upload_TooLarge_Rejected()             // 1 048 577 bytes → size message
[Fact] public async Task Preview_FlagsExistingLabel()           // existing "Nounou" → "déjà présente"
[Fact] public async Task Confirm_Revalidates()                  // confirm with base64 of a file whose category no longer exists → errors shown, nothing saved
[Fact] public async Task RecurringList_ShowsImportButtons()
```
- [ ] **Step 2: Run** `dotnet test --filter FullyQualifiedName~RecurringImportPageTests` — Expected: FAIL (404).
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass, no warnings.
- [ ] **Step 5: Commit** `git add -A src tests && git commit -m "feat: import recurring expenses from the Excel template"`; add one line to the README feature list in the same commit.
