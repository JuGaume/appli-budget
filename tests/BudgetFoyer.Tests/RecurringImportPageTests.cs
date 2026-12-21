using System.Net;
using System.Text.RegularExpressions;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using BudgetFoyer.Web.Import;
using ClosedXML.Excel;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

public class RecurringImportPageTests
{
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private static readonly IReadOnlyList<Category> Cats =
        new[] { "Prêt immobilier", "Nounou", "Courses", "Énergie", "Assurances", "Loisirs", "Autre" }
            .Select((n, i) => new Category { Id = i + 1, Name = n }).ToList();

    private static byte[] Workbook(Action<IXLWorksheet> fill)
    {
        using var src = new MemoryStream(RecurringTemplate.Build(Cats, "Alice", "Bob"));
        using var wb = new XLWorkbook(src);
        var ws = wb.Worksheet(1);
        ws.Range(2, 1, 2, 8).Clear(XLClearOptions.Contents);
        fill(ws);
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    /// <summary>Incompressible filler (random hex, off to the side) to make the file close to the 1 Mo limit.</summary>
    private static void Ballast(IXLWorksheet ws, int cells)
    {
        var rnd = new Random(1);
        for (var i = 0; i < cells; i++)
            ws.Cell(100 + i, 12).Value = Convert.ToHexString(RandomBytes(rnd, 15_000));
    }

    private static byte[] RandomBytes(Random rnd, int n) { var b = new byte[n]; rnd.NextBytes(b); return b; }

    private static void Row(IXLWorksheet ws, int r, string label, string cat, decimal amount)
    {
        ws.Cell(r, 1).Value = label; ws.Cell(r, 2).Value = cat; ws.Cell(r, 3).Value = amount; ws.Cell(r, 4).Value = "Mensuelle";
        ws.Cell(r, 5).Value = "01/2026"; ws.Cell(r, 7).Value = "Commun"; ws.Cell(r, 8).Value = "Non";
    }

    private static byte[] TwoRows() => Workbook(ws => { Row(ws, 2, "Nounou", "Nounou", 500); Row(ws, 3, "Cantine", "Autre", 80); });

    private static async Task<string> TokenAsync(HttpClient c)
    {
        var html = await (await c.GetAsync("/Recurring/Import")).Content.ReadAsStringAsync();
        return Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
    }

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient c, byte[] bytes)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(await TokenAsync(c)), "__RequestVerificationToken" },
            { new ByteArrayContent(bytes), "Upload", "depenses.xlsx" },
        };
        return await c.PostAsync("/Recurring/Import?handler=Check", form);
    }

    private static async Task<HttpResponseMessage> ConfirmAsync(HttpClient c, byte[] bytes) =>
        await c.PostAsync("/Recurring/Import?handler=Confirm", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await TokenAsync(c),
            ["FileBase64"] = Convert.ToBase64String(bytes),
        }));

    private static async Task<int> CountAsync(TestWebFactory f)
    {
        using var scope = f.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<BudgetRepository>().LoadAsync()).Recurring.Count;
    }

    [Fact]
    public async Task Template_DownloadsXlsxWithNames()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var r = await c.GetAsync("/Recurring/Import?handler=Template");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(Xlsx, r.Content.Headers.ContentType!.MediaType);
        Assert.Equal("modele-depenses-habituelles.xlsx", r.Content.Headers.ContentDisposition!.FileName?.Trim('"'));
        using var wb = new XLWorkbook(await r.Content.ReadAsStreamAsync());
        var values = wb.Worksheet("Listes").CellsUsed().Select(x => x.GetString()).ToList();
        Assert.Contains("Alice", values);
        Assert.Contains("Bob", values);
    }

    [Fact]
    public async Task Upload_Valid_ShowsPreviewAndSavesNothing()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var r = await UploadAsync(c, TwoRows());
        var html = await r.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Importer 2 dépenses", html);
        Assert.Contains("Cantine", html);
        Assert.Equal(0, await CountAsync(f));
    }

    [Fact]
    public async Task Confirm_SavesAllAndRedirects()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var r = await ConfirmAsync(c, TwoRows());
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/Recurring", r.Headers.Location!.OriginalString);
        Assert.Equal(2, await CountAsync(f));
        var html = WebUtility.HtmlDecode(await (await c.GetAsync("/Recurring")).Content.ReadAsStringAsync());
        Assert.Contains("Nounou", html);
        Assert.Contains("Cantine", html);
        Assert.Contains("2 dépenses importées.", html);
    }

    [Fact]
    public async Task Upload_WithErrors_SavesNothing()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var bytes = Workbook(ws => { Row(ws, 2, "Nounou", "Nounou", 500); Row(ws, 3, "Cantine", "Inconnue", 80); });
        var html = await (await UploadAsync(c, bytes)).Content.ReadAsStringAsync();
        Assert.Contains("Le fichier contient des erreurs", html);
        Assert.Contains("Ligne 3 :", html);
        Assert.DoesNotContain("Importer 1 dépense", html);
        Assert.DoesNotContain("FileBase64", html);
        Assert.Equal(0, await CountAsync(f));
    }

    [Fact]
    public async Task Upload_NotExcel_ShowsMessage()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var r = await UploadAsync(c, "pas un excel"u8.ToArray());
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Fichier illisible", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Upload_TooLarge_Rejected()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = await (await UploadAsync(c, new byte[1_048_577])).Content.ReadAsStringAsync();
        Assert.Contains("Choisissez un fichier Excel de 1 Mo au plus.", html);
    }

    [Fact]
    public async Task Upload_Missing_Rejected()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var form = new MultipartFormDataContent { { new StringContent(await TokenAsync(c)), "__RequestVerificationToken" } };
        var html = await (await c.PostAsync("/Recurring/Import?handler=Check", form)).Content.ReadAsStringAsync();
        Assert.Contains("Choisissez un fichier Excel de 1 Mo au plus.", html);
    }

    [Fact]
    public async Task Preview_FlagsExistingLabel()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<BudgetRepository>().AddAsync(new RecurringExpense
            {
                Label = "nounou", CategoryId = 2, Amount = 400, PeriodMonths = 1, Start = new YearMonth(2025, 1),
            });
        var html = await (await UploadAsync(c, TwoRows())).Content.ReadAsStringAsync();
        Assert.Single(Regex.Matches(html, "déjà présente"));
    }

    [Fact]
    public async Task Confirm_Revalidates()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var bytes = Workbook(ws => Row(ws, 2, "Truc", "Disparue", 10));
        var r = await ConfirmAsync(c, bytes);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Ligne 2 :", await r.Content.ReadAsStringAsync());
        Assert.Equal(0, await CountAsync(f));
    }

    [Fact]
    public async Task Upload_BigValidFile_RoundTripsThroughHiddenField()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var bytes = Workbook(ws => { Row(ws, 2, "Nounou", "Nounou", 500); Ballast(ws, 62); });
        Assert.InRange(bytes.Length, 900_000, 1_048_576);
        var html = await (await UploadAsync(c, bytes)).Content.ReadAsStringAsync();
        var b64 = Regex.Match(html, "name=\"FileBase64\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        b64 = System.Net.WebUtility.HtmlDecode(b64); // what a browser submits
        Assert.True(b64.Length > 1_000_000, $"b64 length {b64.Length}");
        var r = await c.PostAsync("/Recurring/Import?handler=Confirm", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await TokenAsync(c), ["FileBase64"] = b64,
        }));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal(1, await CountAsync(f));
    }

    [Fact]
    public async Task Confirm_Twice_SecondSavesNothing()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var bytes = TwoRows();
        Assert.Equal(HttpStatusCode.Redirect, (await ConfirmAsync(c, bytes)).StatusCode);
        var second = await ConfirmAsync(c, bytes);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Contains("Ces dépenses semblent déjà importées — rien n'a été ajouté.", WebUtility.HtmlDecode(await second.Content.ReadAsStringAsync()));
        Assert.Equal(2, await CountAsync(f));
    }

    [Fact]
    public async Task Preview_ConfirmButtonDisablesItselfOnSubmit()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = await (await UploadAsync(c, TwoRows())).Content.ReadAsStringAsync();
        Assert.Matches("<form(?=[^>]*handler=Confirm)(?=[^>]*onsubmit=)[^>]*>", html);
    }

    [Fact]
    public async Task Upload_FileLevelError_HasNoPerLineHeading()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = await (await UploadAsync(c, "pas un excel"u8.ToArray())).Content.ReadAsStringAsync();
        Assert.Contains("Fichier illisible", html);
        Assert.DoesNotContain("Le fichier contient des erreurs", html);
    }

    [Fact]
    public async Task Confirm_InvalidBase64_ShowsSizeMessage()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var r = await c.PostAsync("/Recurring/Import?handler=Confirm", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await TokenAsync(c), ["FileBase64"] = "!!!notbase64",
        }));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Choisissez un fichier Excel de 1 Mo au plus.", await r.Content.ReadAsStringAsync());
        Assert.Equal(0, await CountAsync(f));
    }

    [Fact]
    public async Task Confirm_PayloadOverLimit_ShowsSizeMessage()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var r = await ConfirmAsync(c, new byte[1_048_577]);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Choisissez un fichier Excel de 1 Mo au plus.", await r.Content.ReadAsStringAsync());
        Assert.Equal(0, await CountAsync(f));
    }

    [Fact]
    public async Task RecurringList_ShowsImportButtons()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = await (await c.GetAsync("/Recurring")).Content.ReadAsStringAsync();
        Assert.Contains("Télécharger le modèle Excel", html);
        Assert.Contains("Importer depuis Excel", html);
    }

    [Fact]
    public async Task ImportPage_ExplainedAndPreviewMonthsInFull()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var start = WebUtility.HtmlDecode(await (await c.GetAsync("/Recurring/Import")).Content.ReadAsStringAsync());
        Assert.Contains("bf-banner", start);
        Assert.Contains("rien n'est enregistré avant", start);
        var html = WebUtility.HtmlDecode(await (await UploadAsync(c, TwoRows())).Content.ReadAsStringAsync());
        Assert.Contains("janvier 2026", html);
        Assert.Contains("Sans fin", html);
        Assert.Contains("Dépense du foyer", html);
    }
}
