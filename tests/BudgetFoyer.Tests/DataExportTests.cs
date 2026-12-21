using System.Net;
using BudgetFoyer.Core;
using BudgetFoyer.Web.Import;
using ClosedXML.Excel;

namespace BudgetFoyer.Tests;

/// <summary>Export Excel de toutes les données du foyer.</summary>
public class DataExportTests
{
    private static readonly Category[] Cats = [new() { Id = 1, Name = "Logement" }, new() { Id = 2, Name = "Courses" }];
    private static readonly YearMonth Dec = new(2026, 12);

    private static BudgetData Sample() => new(
        Recurring:
        [
            new RecurringExpense { Label = "Loyer", CategoryId = 1, Amount = 900.50m, PeriodMonths = 1, Start = new(2026, 1), Account = Account.Common },
            new RecurringExpense { Label = "Assurance", CategoryId = 1, Amount = 240m, PeriodMonths = 12, Start = new(2026, 3), End = new(2027, 2), Account = Account.B, IsHousehold = true },
        ],
        Incomes: [new Income { Member = Member.A, Label = "Salaire", MonthlyAmount = 2500m, Start = new(2026, 1) }],
        Exceptional: [new ExceptionalExpense { Month = Dec, Label = "Cadeaux", CategoryId = 2, Amount = 150m, Account = Account.A, IsHousehold = false }],
        Actuals: [new CategoryActual { Month = Dec, CategoryId = 2, Amount = 432.10m }],
        Contributions:
        [
            new Contribution { Member = Member.A, Month = Dec, Planned = 800m, Actual = null, Extra = 0m },
            new Contribution { Member = Member.B, Month = Dec, Planned = 650m, Actual = 700m, Extra = 50m },
        ],
        Openings: [new AccountOpening { Account = Account.Common, Month = Dec, Balance = -12.34m }]);

    private static XLWorkbook Open(byte[] bytes) => new(new MemoryStream(bytes));

    [Fact]
    public void Has_one_sheet_per_kind_of_data_in_order()
    {
        using var wb = Open(DataExport.Build(Sample(), Cats, "Alice", "Bob"));
        Assert.Equal(
            ["Dépenses habituelles", "Dépenses exceptionnelles", "Revenus", "Contributions", "Totaux réels", "Soldes de départ", "Catégories"],
            wb.Worksheets.Select(w => w.Name));
    }

    [Fact]
    public void Writes_names_numbers_and_months_as_real_excel_values()
    {
        using var wb = Open(DataExport.Build(Sample(), Cats, "Alice", "Bob"));

        var exc = wb.Worksheet("Dépenses exceptionnelles");
        Assert.Equal(new DateTime(2026, 12, 1), exc.Cell(2, 1).GetDateTime());
        Assert.Equal("Cadeaux", exc.Cell(2, 2).GetString());
        Assert.Equal("Courses", exc.Cell(2, 3).GetString());
        Assert.Equal(150d, exc.Cell(2, 4).GetDouble());
        Assert.Equal("Alice", exc.Cell(2, 5).GetString());
        Assert.Equal("Non", exc.Cell(2, 6).GetString());

        var contrib = wb.Worksheet("Contributions");
        Assert.Equal("Alice", contrib.Cell(2, 2).GetString());
        Assert.True(contrib.Cell(2, 4).IsEmpty());          // pas de montant réel saisi
        Assert.Equal("Bob", contrib.Cell(3, 2).GetString());
        Assert.Equal(700d, contrib.Cell(3, 4).GetDouble());
        Assert.Equal(50d, contrib.Cell(3, 5).GetDouble());

        var inc = wb.Worksheet("Revenus");
        Assert.Equal(2500d, inc.Cell(2, 3).GetDouble());
        Assert.True(inc.Cell(2, 5).IsEmpty());              // sans fin

        Assert.Equal(432.10d, wb.Worksheet("Totaux réels").Cell(2, 3).GetDouble(), 2);
        var open = wb.Worksheet("Soldes de départ");
        Assert.Equal("Commun", open.Cell(2, 1).GetString());
        Assert.Equal(-12.34d, open.Cell(2, 3).GetDouble(), 2);
        Assert.Equal("#,##0.00", open.Cell(2, 3).Style.NumberFormat.Format);
        Assert.Equal(["Courses", "Logement"], wb.Worksheet("Catégories").Column(1).CellsUsed().Skip(1).Select(c => c.GetString()));
    }

    [Fact]
    public void Recurring_sheet_can_be_imported_again_unchanged()
    {
        var data = Sample();
        var bytes = DataExport.Build(data, Cats, "Alice", "Bob");

        var result = RecurringImportReader.Read(new MemoryStream(bytes), Cats, "Alice", "Bob");

        Assert.True(result.Ok, string.Join(" / ", result.Errors));
        static string Key(RecurringExpense r) =>
            $"{r.Label}|{r.CategoryId}|{r.Amount:0.00}|{r.PeriodMonths}|{r.Start}|{r.End}|{r.Account}|{r.IsHousehold}";
        Assert.Equal(data.Recurring.Select(Key).Order(), result.Rows.Select(Key).Order());
    }

    [Fact]
    public void Empty_household_exports_headers_only()
    {
        var empty = new BudgetData([], [], [], [], [], []);
        using var wb = Open(DataExport.Build(empty, [], "Alice", "Bob"));
        Assert.All(wb.Worksheets, ws => Assert.Equal(1, ws.LastRowUsed()!.RowNumber()));
        Assert.True(RecurringImportReader.Read(new MemoryStream(DataExport.Build(empty, [], "Alice", "Bob")), [], "Alice", "Bob").Ok);
    }

    [Fact]
    public async Task Profils_offers_the_download_and_serves_a_dated_xlsx()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var page = WebUtility.HtmlDecode(await c.GetStringAsync("/Profils"));
        Assert.Contains("href=\"/Profils?handler=Export\"", page);
        Assert.Contains("n'est pas chiffré", page);

        var r = await c.GetAsync("/Profils?handler=Export");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", r.Content.Headers.ContentType!.MediaType);
        Assert.Matches(@"^budget-foyer-\d{4}-\d{2}-\d{2}\.xlsx$", r.Content.Headers.ContentDisposition!.FileNameStar ?? r.Content.Headers.ContentDisposition.FileName);
        using var wb = Open(await r.Content.ReadAsByteArrayAsync());
        Assert.Equal(7, wb.Worksheets.Count);
    }
}
