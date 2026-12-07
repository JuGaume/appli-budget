using BudgetFoyer.Core;
using ClosedXML.Excel;

namespace BudgetFoyer.Web.Import;

/// <summary>Builds the Excel template used to bulk-import recurring expenses.</summary>
public static class RecurringTemplate
{
    public const string SheetName = "Dépenses habituelles";
    public const string ListsSheetName = "Listes";

    public static readonly string[] Headers =
        ["Libellé", "Catégorie", "Montant", "Période", "Début", "Fin", "Compte", "Dépense du foyer"];

    public static byte[] Build(IReadOnlyList<Category> categories, string nameA, string nameB)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(SheetName);
        var lists = wb.AddWorksheet(ListsSheetName);

        var periods = Fr.Periods.Select(Fr.PeriodLabel).ToArray();
        var accounts = new[] { AccountNames.Label(Account.Common, nameA, nameB), nameA, nameB };
        var yesNo = new[] { "Oui", "Non" };
        FillColumn(lists, 1, categories.Select(c => c.Name).ToArray());
        FillColumn(lists, 2, periods);
        FillColumn(lists, 3, accounts);
        FillColumn(lists, 4, yesNo);
        lists.Visibility = XLWorksheetVisibility.Hidden;

        for (var i = 0; i < Headers.Length; i++) ws.Cell(1, i + 1).Value = Headers[i];
        var header = ws.Row(1);
        header.Style.Font.Bold = true;
        ws.SheetView.FreezeRows(1);

        ws.Cell(2, 1).Value = "Prêt immobilier";
        ws.Cell(2, 2).Value = categories.Any(c => c.Name == "Prêt immobilier") ? "Prêt immobilier" : categories.FirstOrDefault()?.Name ?? "";
        ws.Cell(2, 3).Value = 950;
        ws.Cell(2, 4).Value = Fr.PeriodLabel(1);
        ws.Cell(2, 5).Value = new DateTime(DateTime.Today.Year, 1, 1);
        ws.Cell(2, 7).Value = accounts[0];
        ws.Cell(2, 8).Value = "Non";

        ws.Range("C2:C501").Style.NumberFormat.Format = "#,##0.00";
        ws.Range("E2:F501").Style.NumberFormat.Format = "mm/yyyy";

        AddList(ws, "B2:B501", lists, 1, categories.Count);
        AddList(ws, "D2:D501", lists, 2, periods.Length);
        AddList(ws, "G2:G501", lists, 3, accounts.Length);
        AddList(ws, "H2:H501", lists, 4, yesNo.Length);

        ws.Columns().AdjustToContents(1, 3);
        ws.Column(1).Width = 28; ws.Column(2).Width = 22; ws.Column(7).Width = 14; ws.Column(8).Width = 18;

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void FillColumn(IXLWorksheet lists, int col, string[] values)
    {
        for (var i = 0; i < values.Length; i++) lists.Cell(i + 1, col).Value = values[i];
    }

    private static void AddList(IXLWorksheet ws, string target, IXLWorksheet lists, int col, int count)
    {
        if (count == 0) return;
        var validation = ws.Range(target).CreateDataValidation();
        validation.List(lists.Range(1, col, count, col));
        validation.IgnoreBlanks = true;
        validation.InCellDropdown = true;
    }
}
