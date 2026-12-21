using BudgetFoyer.Core;
using ClosedXML.Excel;

namespace BudgetFoyer.Web.Import;

/// <summary>
/// Builds a readable (unencrypted) Excel workbook of all the household data, one sheet per kind.
/// The recurring-expense sheet uses the import template's layout so it can be imported again.
/// </summary>
public static class DataExport
{
    public const string ExceptionalSheet = "Dépenses exceptionnelles";
    public const string IncomesSheet = "Revenus";
    public const string ContributionsSheet = "Contributions";
    public const string ActualsSheet = "Totaux réels";
    public const string OpeningsSheet = "Soldes de départ";
    public const string CategoriesSheet = "Catégories";

    private const string MoneyFormat = "#,##0.00";
    private const string MonthFormat = "mm/yyyy";

    public static string FileName(DateOnly today) => $"budget-foyer-{today:yyyy-MM-dd}.xlsx";

    public static byte[] Build(BudgetData data, IReadOnlyList<Category> categories, string nameA, string nameB)
    {
        string Cat(int id) => categories.FirstOrDefault(c => c.Id == id)?.Name ?? "?";
        string Acc(Account a) => AccountNames.Label(a, nameA, nameB);
        string Who(Member m) => m == Member.A ? nameA : nameB;
        static string YesNo(bool b) => b ? "Oui" : "Non";

        using var wb = new XLWorkbook();

        Sheet(wb, RecurringTemplate.SheetName, RecurringTemplate.Headers,
            data.Recurring.OrderBy(r => r.Label, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Start),
            r => [r.Label, Cat(r.CategoryId), r.Amount, Fr.PeriodLabel(r.PeriodMonths), Month(r.Start), Month(r.End), Acc(r.Account), YesNo(r.IsHousehold)],
            money: [3], months: [5, 6]);

        Sheet(wb, ExceptionalSheet, ["Mois", "Libellé", "Catégorie", "Montant", "Compte", "Dépense du foyer"],
            data.Exceptional.OrderBy(e => e.Month).ThenBy(e => e.Label, StringComparer.CurrentCultureIgnoreCase),
            e => [Month(e.Month), e.Label, Cat(e.CategoryId), e.Amount, Acc(e.Account), YesNo(e.IsHousehold)],
            money: [4], months: [1]);

        Sheet(wb, IncomesSheet, ["Personne", "Libellé", "Montant mensuel", "Début", "Fin"],
            data.Incomes.OrderBy(i => i.Member).ThenBy(i => i.Start),
            i => [Who(i.Member), i.Label, i.MonthlyAmount, Month(i.Start), Month(i.End)],
            money: [3], months: [4, 5]);

        Sheet(wb, ContributionsSheet, ["Mois", "Personne", "Prévu", "Réel", "Versement exceptionnel (hors partage)"],
            data.Contributions.OrderBy(c => c.Month).ThenBy(c => c.Member),
            c => [Month(c.Month), Who(c.Member), c.Planned, c.Actual is { } a ? a : Blank.Value, c.Extra],
            money: [3, 4, 5], months: [1]);

        Sheet(wb, ActualsSheet, ["Mois", "Catégorie", "Montant réel"],
            data.Actuals.OrderBy(a => a.Month).ThenBy(a => Cat(a.CategoryId), StringComparer.CurrentCultureIgnoreCase),
            a => [Month(a.Month), Cat(a.CategoryId), a.Amount],
            money: [3], months: [1]);

        Sheet(wb, OpeningsSheet, ["Compte", "Mois du solde", "Solde en début de mois"],
            (data.Openings ?? []).OrderBy(o => o.Account),
            o => [Acc(o.Account), Month(o.Month), o.Balance],
            money: [3], months: [2]);

        Sheet(wb, CategoriesSheet, ["Catégorie"],
            categories.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase),
            c => [c.Name], money: [], months: []);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static XLCellValue Month(YearMonth? m) => m is { } v ? new DateTime(v.Year, v.Month, 1) : Blank.Value;

    private static void Sheet<T>(XLWorkbook wb, string name, string[] headers, IEnumerable<T> rows,
        Func<T, XLCellValue[]> cells, int[] money, int[] months)
    {
        var ws = wb.AddWorksheet(name);
        for (var c = 0; c < headers.Length; c++) ws.Cell(1, c + 1).Value = headers[c];
        ws.Row(1).Style.Font.Bold = true;
        ws.SheetView.FreezeRows(1);

        var r = 2;
        foreach (var row in rows)
        {
            var values = cells(row);
            for (var c = 0; c < values.Length; c++) ws.Cell(r, c + 1).Value = values[c];
            r++;
        }

        var last = Math.Max(r - 1, 2);
        foreach (var c in money) ws.Range(2, c, last, c).Style.NumberFormat.Format = MoneyFormat;
        foreach (var c in months) ws.Range(2, c, last, c).Style.NumberFormat.Format = MonthFormat;
        ws.Columns(1, headers.Length).AdjustToContents(1, Math.Min(last, 200));
    }
}
