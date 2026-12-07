using System.Globalization;
using BudgetFoyer.Core;
using ClosedXML.Excel;

namespace BudgetFoyer.Web.Import;

public record ImportResult(IReadOnlyList<RecurringExpense> Rows, IReadOnlyList<string> Errors, bool IsFileLevel = false)
{
    public bool Ok => Errors.Count == 0;
}

/// <summary>Reads a filled-in recurring-expense template; reports every invalid cell with its Excel row number.</summary>
public static class RecurringImportReader
{
    public const int MaxRows = 500;
    private const int Columns = 8;

    private static ImportResult Fail(string message) => new([], [message], true);

    public static ImportResult Read(Stream xlsx, IReadOnlyList<Category> categories, string nameA, string nameB)
    {
        XLWorkbook wb;
        try { wb = new XLWorkbook(xlsx); }
        catch (Exception) { return Fail("Fichier illisible : envoyez un fichier Excel (.xlsx) créé à partir du modèle."); }

        using (wb)
        {
            IXLWorksheet? ws = null;
            try
            {
                ws = wb.TryGetWorksheet(RecurringTemplate.SheetName, out var named) ? named : wb.Worksheets.FirstOrDefault();
                if (ws is null || !HeadersMatch(ws))
                    return Fail("Ce fichier ne suit pas le modèle. Téléchargez le modèle et recopiez-y vos données.");
                return ReadRows(ws, categories, nameA, nameB);
            }
            catch (Exception)
            {
                return Fail("Fichier illisible : envoyez un fichier Excel (.xlsx) créé à partir du modèle.");
            }
        }
    }

    private static bool HeadersMatch(IXLWorksheet ws)
    {
        for (var i = 0; i < Columns; i++)
            if (!string.Equals(ws.Cell(1, i + 1).GetString().Trim(), RecurringTemplate.Headers[i], StringComparison.OrdinalIgnoreCase))
                return false;
        return true;
    }

    private static ImportResult ReadRows(IXLWorksheet ws, IReadOnlyList<Category> categories, string nameA, string nameB)
    {
        var last = ws.LastRowUsed()?.RowNumber() ?? 1;
        var rowNumbers = new List<int>();
        for (var r = 2; r <= last; r++)
            if (Enumerable.Range(1, Columns).Any(c => !ws.Cell(r, c).IsEmpty() && ws.Cell(r, c).GetString().Trim().Length > 0))
                rowNumbers.Add(r);
        if (rowNumbers.Count > MaxRows) return Fail($"Le fichier contient plus de {MaxRows} lignes.");

        var rows = new List<RecurringExpense>();
        var errors = new List<string>();
        foreach (var r in rowNumbers)
        {
            var before = errors.Count;
            void Err(string problem) => errors.Add($"Ligne {r} : {problem}");

            var label = ws.Cell(r, 1).GetString().Trim();
            if (label.Length == 0) Err("le libellé est obligatoire.");

            var catName = ws.Cell(r, 2).GetString().Trim();
            var category = categories.FirstOrDefault(c => string.Equals(c.Name.Trim(), catName, StringComparison.OrdinalIgnoreCase));
            if (category is null) Err($"catégorie inconnue « {catName} ».");

            if (!TryAmount(ws.Cell(r, 3), out var amount) || amount <= 0)
                Err("le montant doit être un nombre supérieur à 0 avec 2 décimales au plus.");

            var periodText = ws.Cell(r, 4).GetString().Trim();
            var period = Fr.Periods.Where(p => string.Equals(Fr.PeriodLabel(p), periodText, StringComparison.OrdinalIgnoreCase)).Select(p => (int?)p).FirstOrDefault();
            if (period is null) Err($"période inconnue « {periodText} » (Mensuelle, Trimestrielle ou Annuelle).");

            var hasStart = TryMonth(ws.Cell(r, 5), out var start);
            if (!hasStart) Err("le mois de début est invalide.");
            YearMonth? end = null;
            var endCell = ws.Cell(r, 6);
            if (!endCell.IsEmpty() && endCell.GetString().Trim().Length > 0)
            {
                if (TryMonth(endCell, out var e)) end = e;
                else Err("le mois de fin est invalide.");
            }
            if (hasStart && end is { } endValue && endValue < start) Err("la fin doit être postérieure ou égale au début.");

            var accountText = ws.Cell(r, 7).GetString().Trim();
            var accountFound = TryAccount(accountText, nameA, nameB, out var account);
            if (!accountFound) Err($"compte inconnu « {accountText} ».");

            var householdText = ws.Cell(r, 8).GetString().Trim();
            var household = false;
            if (string.Equals(householdText, "Oui", StringComparison.OrdinalIgnoreCase)) household = true;
            else if (householdText.Length > 0 && !string.Equals(householdText, "Non", StringComparison.OrdinalIgnoreCase))
                Err("« Dépense du foyer » doit valoir Oui ou Non.");

            if (errors.Count == before)
                rows.Add(new RecurringExpense
                {
                    Label = label, CategoryId = category!.Id, Amount = amount, PeriodMonths = period!.Value,
                    Start = start, End = end, Account = account, IsHousehold = account != Account.Common && household,
                });
        }
        return errors.Count > 0 ? new ImportResult([], errors) : new ImportResult(rows, errors);
    }

    private static bool TryAccount(string text, string nameA, string nameB, out Account account)
    {
        foreach (var a in new[] { Account.Common, Account.A, Account.B })
            if (string.Equals(AccountNames.Label(a, nameA, nameB).Trim(), text, StringComparison.OrdinalIgnoreCase))
            {
                account = a;
                return true;
            }
        account = Account.Common;
        return false;
    }

    private static bool TryAmount(IXLCell cell, out decimal amount)
    {
        amount = 0;
        if (cell.DataType == XLDataType.Number)
        {
            var raw = cell.GetDouble();
            if (double.IsNaN(raw) || Math.Abs(raw) > 1e15) return false;
            var d = (decimal)raw;
            if (Math.Round(d, 2) != d) return false;
            amount = d;
            return true;
        }
        return MoneyParser.TryParse(cell.GetString(), out amount);
    }

    private static bool TryMonth(IXLCell cell, out YearMonth month)
    {
        month = default;
        if (cell.DataType == XLDataType.DateTime)
        {
            var d = cell.GetDateTime();
            if (d.Year is < 1900 or > 2100) return false;
            month = new YearMonth(d.Year, d.Month);
            return true;
        }
        if (cell.DataType == XLDataType.Number)
        {
            // A date whose format was lost shows up as a serial number (e.g. 46023).
            try
            {
                var d = DateTime.FromOADate(cell.GetDouble());
                if (d.Year is < 1900 or > 2100) return false;
                month = new YearMonth(d.Year, d.Month);
                return true;
            }
            catch (ArgumentException) { return false; }
        }
        var text = cell.GetString().Trim();
        if (text.Contains('/'))
        {
            var parts = text.Split('/');
            if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var m)
                && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var y) && y is >= 1900 and <= 2100 && m is >= 1 and <= 12)
            {
                month = new YearMonth(y, m);
                return true;
            }
            return false;
        }
        return MonthParser.TryParse(text, out month);
    }
}
