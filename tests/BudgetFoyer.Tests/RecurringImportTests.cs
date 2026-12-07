using BudgetFoyer.Core;
using BudgetFoyer.Web.Import;
using ClosedXML.Excel;

namespace BudgetFoyer.Tests;

public class RecurringImportTests
{
    private static readonly IReadOnlyList<Category> Cats =
        [new Category { Id = 1, Name = "Prêt immobilier" }, new Category { Id = 2, Name = "Nounou" }, new Category { Id = 3, Name = "Courses" }];

    private static MemoryStream Workbook(Action<IXLWorksheet> fill)
    {
        using var src = new MemoryStream(RecurringTemplate.Build(Cats, "Alice", "Bob"));
        using var wb = new XLWorkbook(src);
        var ws = wb.Worksheet(1);
        ws.Range(2, 1, 2, 8).Clear(XLClearOptions.Contents);
        fill(ws);
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return ms;
    }

    private static ImportResult Read(Action<IXLWorksheet> fill) => RecurringImportReader.Read(Workbook(fill), Cats, "Alice", "Bob");

    private static void Row(IXLWorksheet ws, int r, string label, string cat, XLCellValue amount, string period, XLCellValue start, XLCellValue end, string account = "Commun", string household = "Non")
    {
        ws.Cell(r, 1).Value = label; ws.Cell(r, 2).Value = cat; ws.Cell(r, 3).Value = amount; ws.Cell(r, 4).Value = period;
        ws.Cell(r, 5).Value = start; ws.Cell(r, 6).Value = end; ws.Cell(r, 7).Value = account; ws.Cell(r, 8).Value = household;
    }

    [Fact]
    public void Template_HasHeadersListsAndExampleRow()
    {
        using var wb = new XLWorkbook(new MemoryStream(RecurringTemplate.Build(Cats, "Alice", "Bob")));
        var ws = wb.Worksheet("Dépenses habituelles");
        for (var i = 0; i < RecurringTemplate.Headers.Length; i++) Assert.Equal(RecurringTemplate.Headers[i], ws.Cell(1, i + 1).GetString());
        Assert.Equal(XLWorksheetVisibility.Hidden, wb.Worksheet("Listes").Visibility);
        Assert.Equal(XLAllowedValues.List, ws.Cell("B2").GetDataValidation()!.AllowedValues);
        Assert.NotEqual("", ws.Cell("A2").GetString());
    }

    [Fact]
    public void Read_TemplateExampleRow_IsOneValidExpense()
    {
        var r = RecurringImportReader.Read(new MemoryStream(RecurringTemplate.Build(Cats, "Alice", "Bob")), Cats, "Alice", "Bob");
        Assert.True(r.Ok, string.Join("|", r.Errors));
        var e = Assert.Single(r.Rows);
        Assert.Equal(Account.Common, e.Account);
        Assert.Equal(1, e.PeriodMonths);
        Assert.Equal(950m, e.Amount);
    }

    [Fact]
    public void Read_FullRow_MapsEveryColumn()
    {
        var r = Read(ws => Row(ws, 2, "Nounou", "Nounou", 1800, "Trimestrielle", "01/2026", "12/2026", "Bob", "Oui"));
        Assert.True(r.Ok, string.Join("|", r.Errors));
        var e = Assert.Single(r.Rows);
        Assert.Equal("Nounou", e.Label); Assert.Equal(2, e.CategoryId); Assert.Equal(1800m, e.Amount);
        Assert.Equal(3, e.PeriodMonths); Assert.Equal(new YearMonth(2026, 1), e.Start); Assert.Equal(new YearMonth(2026, 12), e.End);
        Assert.Equal(Account.B, e.Account); Assert.True(e.IsHousehold);
    }

    [Fact]
    public void Read_CommonForcesNotHousehold()
    {
        var r = Read(ws => Row(ws, 2, "X", "Courses", 10, "Mensuelle", "01/2026", "", "Commun", "Oui"));
        Assert.False(Assert.Single(r.Rows).IsHousehold);
    }

    [Fact]
    public void Read_AcceptsDateCellAndBothTextFormats()
    {
        var r = Read(ws =>
        {
            Row(ws, 2, "A", "Courses", 1, "Mensuelle", new DateTime(2026, 1, 15), "");
            Row(ws, 3, "B", "Courses", 1, "Mensuelle", "01/2026", "");
            Row(ws, 4, "C", "Courses", 1, "Mensuelle", "2026-01", "");
        });
        Assert.True(r.Ok, string.Join("|", r.Errors));
        Assert.All(r.Rows, e => Assert.Equal(new YearMonth(2026, 1), e.Start));
        Assert.Equal(3, r.Rows.Count);
    }

    [Fact]
    public void Read_TwoDigitYearText_IsInvalid()
    {
        var r = Read(ws => Row(ws, 2, "A", "Courses", 1, "Mensuelle", "01/26", ""));
        Assert.False(r.Ok);
        Assert.Contains("Ligne 2 : le mois de début est invalide.", r.Errors);
    }

    [Fact]
    public void Read_NumericMonthCell_IsTreatedAsDateSerial()
    {
        var serial = new DateTime(2026, 1, 15).ToOADate();
        var ok = Read(ws => Row(ws, 2, "A", "Courses", 1, "Mensuelle", serial, ""));
        Assert.True(ok.Ok, string.Join("|", ok.Errors));
        Assert.Equal(new YearMonth(2026, 1), Assert.Single(ok.Rows).Start);
        var bad = Read(ws => Row(ws, 2, "A", "Courses", 1, "Mensuelle", 100000, ""));
        Assert.Contains("Ligne 2 : le mois de début est invalide.", bad.Errors);
    }

    [Fact]
    public void Read_AmountNumberOrFrenchText()
    {
        var ok = Read(ws =>
        {
            Row(ws, 2, "A", "Courses", 12.5, "Mensuelle", "01/2026", "");
            Row(ws, 3, "B", "Courses", "12,50", "Mensuelle", "01/2026", "");
        });
        Assert.True(ok.Ok, string.Join("|", ok.Errors));
        Assert.All(ok.Rows, e => Assert.Equal(12.50m, e.Amount));

        var bad = Read(ws => Row(ws, 2, "A", "Courses", "12,505", "Mensuelle", "01/2026", ""));
        Assert.Single(bad.Errors);
        Assert.StartsWith("Ligne 2 : le montant", bad.Errors[0]);
    }

    [Fact]
    public void Read_NumericAmountWithThreeDecimals_IsRejected()
    {
        var r = Read(ws => Row(ws, 2, "A", "Courses", 12.505, "Mensuelle", "01/2026", ""));
        Assert.StartsWith("Ligne 2 : le montant", Assert.Single(r.Errors));
    }

    [Fact]
    public void Read_HugeNumericAmount_IsRowErrorNotException()
    {
        var r = Read(ws => Row(ws, 2, "A", "Courses", 1E+30, "Mensuelle", "01/2026", ""));
        Assert.StartsWith("Ligne 2 : le montant", Assert.Single(r.Errors));
    }

    [Fact]
    public void Read_ReportsAllErrorsWithRowNumbers()
    {
        var r = Read(ws =>
        {
            Row(ws, 2, "Ok", "Courses", 10, "Mensuelle", "01/2026", "");
            Row(ws, 3, "Mauvais", "Couses", 10, "Mensuelle", "01/2026", "");
            Row(ws, 4, "Ok2", "Courses", 10, "Mensuelle", "01/2026", "");
            Row(ws, 5, "Fin", "Courses", 10, "Mensuelle", "06/2026", "01/2026");
        });
        Assert.Equal(2, r.Errors.Count);
        Assert.StartsWith("Ligne 3 : ", r.Errors[0]); Assert.Contains("Couses", r.Errors[0]);
        Assert.StartsWith("Ligne 5 : ", r.Errors[1]);
        Assert.Empty(r.Rows);
    }

    [Fact]
    public void Read_SkipsEmptyRows()
    {
        var r = Read(ws =>
        {
            Row(ws, 2, "A", "Courses", 10, "Mensuelle", "01/2026", "");
            Row(ws, 5, "B", "Courses", 10, "Mensuelle", "01/2026", "");
        });
        Assert.True(r.Ok, string.Join("|", r.Errors));
        Assert.Equal(2, r.Rows.Count);
    }

    [Fact]
    public void Read_WrongHeaders()
    {
        var r = Read(ws => { ws.Cell(1, 1).Value = "Catégorie"; ws.Cell(1, 2).Value = "Libellé"; });
        Assert.Equal(["Ce fichier ne suit pas le modèle. Téléchargez le modèle et recopiez-y vos données."], r.Errors);
        Assert.Empty(r.Rows);
    }

    [Fact]
    public void Read_NotAnExcelFile()
    {
        var r = RecurringImportReader.Read(new MemoryStream("a;b;c"u8.ToArray()), Cats, "Alice", "Bob");
        Assert.Equal(["Fichier illisible : envoyez un fichier Excel (.xlsx) créé à partir du modèle."], r.Errors);
    }

    [Fact]
    public void Read_TooManyRows()
    {
        var r = Read(ws => { for (var i = 2; i <= 502; i++) Row(ws, i, "L" + i, "Courses", 1, "Mensuelle", "01/2026", ""); });
        Assert.Equal(["Le fichier contient plus de 500 lignes."], r.Errors);
        Assert.Empty(r.Rows);
    }

    [Fact]
    public void Read_CaseAndSpacesInListValues()
    {
        var r = Read(ws => Row(ws, 2, " X ", " courses ", 10, " mensuelle ", "01/2026", "", " commun ", " oui "));
        Assert.True(r.Ok, string.Join("|", r.Errors));
        var e = Assert.Single(r.Rows);
        Assert.Equal("X", e.Label); Assert.Equal(3, e.CategoryId); Assert.Equal(Account.Common, e.Account);
    }
}
