using System.Net;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

public sealed class CategoryRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly BudgetDbContext _db;
    private readonly BudgetRepository _repo;

    public CategoryRepositoryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _db = new BudgetDbContext(new DbContextOptionsBuilder<BudgetDbContext>().UseSqlite(_connection).Options);
        _db.Database.Migrate();
        _repo = new BudgetRepository(_db);
    }

    public void Dispose() { _db.Dispose(); _connection.Dispose(); }

    private async Task<int> IdOf(string name) => (await _repo.GetCategoriesAsync()).Single(c => c.Name == name).Id;

    [Fact]
    public async Task Seed_DoesNotRecreateDeletedOrRenamedDefaults()
    {
        await _repo.SeedCategoriesAsync();
        var autre = await IdOf("Autre");
        await _repo.RenameCategoryAsync(await IdOf("Loisirs"), "Sorties");
        await _repo.DeleteCategoryAsync(autre, moveTo: null);

        await _repo.SeedCategoriesAsync();

        var names = (await _repo.GetCategoriesAsync()).Select(c => c.Name).ToList();
        Assert.DoesNotContain("Autre", names);
        Assert.DoesNotContain("Loisirs", names);
        Assert.Contains("Sorties", names);
    }

    [Fact]
    public async Task Delete_WithTarget_MovesEverythingAndMergesActuals()
    {
        await _repo.SeedCategoriesAsync();
        var from = await IdOf("Autre");
        var to = await IdOf("Courses");
        var m = new YearMonth(2026, 12);
        await _repo.AddAsync(new RecurringExpense { Label = "Orange", CategoryId = from, Amount = 40, Start = m });
        await _repo.AddAsync(new ExceptionalExpense { Label = "Cadeau", CategoryId = from, Amount = 30, Month = m });
        await _repo.AddAsync(new CategoryActual { CategoryId = from, Amount = 50, Month = m });
        await _repo.AddAsync(new CategoryActual { CategoryId = to, Amount = 200, Month = m });
        await _repo.AddAsync(new CategoryActual { CategoryId = from, Amount = 10, Month = m.AddMonths(-1) });

        Assert.Equal(4, await _repo.CategoryUsageAsync(from));
        await _repo.DeleteCategoryAsync(from, moveTo: to);

        var data = await _repo.LoadAsync();
        Assert.DoesNotContain(await _repo.GetCategoriesAsync(), c => c.Id == from);
        Assert.All(data.Recurring, r => Assert.Equal(to, r.CategoryId));
        Assert.All(data.Exceptional, e => Assert.Equal(to, e.CategoryId));
        Assert.Equal(250m, data.Actuals.Single(a => a.Month == m).Amount);
        Assert.Equal(10m, data.Actuals.Single(a => a.Month == m.AddMonths(-1)).Amount);
        Assert.All(data.Actuals, a => Assert.Equal(to, a.CategoryId));
    }
}

public class CategoryPagesTests
{
    private static async Task<BudgetData> LoadAsync(TestWebFactory f)
    {
        using var scope = f.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<BudgetRepository>().LoadAsync();
    }

    private static async Task<IReadOnlyList<Category>> CategoriesAsync(TestWebFactory f)
    {
        using var scope = f.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<BudgetRepository>().GetCategoriesAsync();
    }

    private static async Task<string> Html(HttpResponseMessage r) => WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());

    [Fact]
    public async Task Page_ListsCategoriesWithUsage_AndIsInMenu()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var html = await Html(await c.GetAsync("/Categories"));

        Assert.Contains("Catégories", html);
        Assert.Contains("Prêt immobilier", html);
        Assert.Contains("bf-card", html);
        Assert.Contains("href=\"/Categories\"", html);
    }

    [Fact]
    public async Task Add_Valid_AppearsInList()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var r = await TestWebFactory.PostFormAsync(c, "/Categories?handler=Add", new() { ["NewName"] = "  Bébé " }, "/Categories");

        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains(await CategoriesAsync(f), x => x.Name == "Bébé");
    }

    [Theory]
    [InlineData("", "nom")]
    [InlineData("courses", "existe déjà")]
    public async Task Add_Invalid_ShowsErrorAndSavesNothing(string name, string expected)
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var before = (await CategoriesAsync(f)).Count;

        var r = await TestWebFactory.PostFormAsync(c, "/Categories?handler=Add", new() { ["NewName"] = name }, "/Categories");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains(expected, await Html(r));
        Assert.Equal(before, (await CategoriesAsync(f)).Count);
    }

    [Fact]
    public async Task Rename_KeepsExpensesAttached()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var autre = (await CategoriesAsync(f)).Single(x => x.Name == "Autre").Id;
        using (var scope = f.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<BudgetRepository>().AddAsync(
                new RecurringExpense { Label = "Orange", CategoryId = autre, Amount = 40, Start = new YearMonth(2026, 1) });

        var r = await TestWebFactory.PostFormAsync(c, "/Categories?handler=Rename",
            new() { ["Id"] = autre.ToString(), ["Name"] = "Téléphone & internet" }, "/Categories");

        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("Téléphone & internet", await Html(await c.GetAsync("/Recurring")));
    }

    [Fact]
    public async Task Rename_ToExistingName_IsRejected()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var autre = (await CategoriesAsync(f)).Single(x => x.Name == "Autre").Id;

        var r = await TestWebFactory.PostFormAsync(c, "/Categories?handler=Rename",
            new() { ["Id"] = autre.ToString(), ["Name"] = "LOISIRS" }, "/Categories");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("existe déjà", await Html(r));
        Assert.Contains(await CategoriesAsync(f), x => x.Name == "Autre");
    }

    [Fact]
    public async Task Delete_Unused_Removes()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var id = (await CategoriesAsync(f)).Single(x => x.Name == "Assurances").Id;

        var r = await TestWebFactory.PostFormAsync(c, "/Categories?handler=Delete", new() { ["Id"] = id.ToString() }, "/Categories");

        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.DoesNotContain(await CategoriesAsync(f), x => x.Id == id);
    }

    [Fact]
    public async Task Delete_Used_WithoutTarget_IsRefused_WithTarget_Moves()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var cats = await CategoriesAsync(f);
        var autre = cats.Single(x => x.Name == "Autre").Id;
        var loisirs = cats.Single(x => x.Name == "Loisirs").Id;
        using (var scope = f.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<BudgetRepository>().AddAsync(
                new RecurringExpense { Label = "Netflix", CategoryId = autre, Amount = 15, Start = new YearMonth(2026, 1) });

        var refused = await TestWebFactory.PostFormAsync(c, "/Categories?handler=Delete", new() { ["Id"] = autre.ToString() }, "/Categories");
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        Assert.Contains("Choisissez la catégorie", await Html(refused));
        Assert.Contains(await CategoriesAsync(f), x => x.Id == autre);

        var moved = await TestWebFactory.PostFormAsync(c, "/Categories?handler=Delete",
            new() { ["Id"] = autre.ToString(), ["MoveTo"] = loisirs.ToString() }, "/Categories");
        Assert.Equal(HttpStatusCode.Redirect, moved.StatusCode);
        Assert.Equal(loisirs, Assert.Single((await LoadAsync(f)).Recurring).CategoryId);
        Assert.DoesNotContain(await CategoriesAsync(f), x => x.Id == autre);
    }

    [Fact]
    public async Task Delete_LastCategory_IsRefused()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var cats = await CategoriesAsync(f);
        foreach (var x in cats.Skip(1))
            await TestWebFactory.PostFormAsync(c, "/Categories?handler=Delete", new() { ["Id"] = x.Id.ToString() }, "/Categories");

        var r = await TestWebFactory.PostFormAsync(c, "/Categories?handler=Delete", new() { ["Id"] = cats[0].Id.ToString() }, "/Categories");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("au moins une catégorie", await Html(r));
        Assert.Single(await CategoriesAsync(f));
    }

    [Fact]
    public async Task Page_IsExplained()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            var cat = (await repo.GetCategoriesAsync()).First();
            await repo.AddAsync(new RecurringExpense { Label = "X", CategoryId = cat.Id, Amount = 10, Account = Account.Common, Start = new YearMonth(DateTime.Today.Year, DateTime.Today.Month) });
        }
        var html = await Html(await c.GetAsync("/Categories"));
        Assert.Contains("<title>Catégories de dépenses", html);
        Assert.Contains("Catégories de dépenses</h1>", html);
        Assert.Contains("bf-banner", html);
        Assert.Contains("« Où part l'argent »", html);
        Assert.Contains("dépenses habituelles, dépenses exceptionnelles et totaux réels", html);
        Assert.Contains("Saisies rattachées", html);
        Assert.Contains("1 saisie", html);
        Assert.Contains("Aucune", html);
        Assert.DoesNotContain("élément", html);
    }
}
