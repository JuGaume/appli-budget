using System.Net;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

public class ProfileTests
{
    private static string PathOf(HttpResponseMessage r)
    {
        var loc = r.Headers.Location!;
        return loc.IsAbsoluteUri ? loc.AbsolutePath : loc.OriginalString.Split('?')[0];
    }

    private static Dictionary<string, string> Names(string a, string b) =>
        new() { ["NameA"] = a, ["NameB"] = b };

    private static async Task<IReadOnlyList<Profile>> ProfilesAsync(TestWebFactory f)
    {
        using var scope = f.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<BudgetRepository>().GetProfilesAsync();
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/Forecast")]
    [InlineData("/Incomes")]
    [InlineData("/Profils")]
    public async Task Without_profiles_pages_redirect_to_setup(string url)
    {
        using var f = new TestWebFactory();
        var response = await f.CreateNoRedirectClient().GetAsync(url);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Setup", PathOf(response));
    }

    [Fact]
    public async Task Without_profiles_health_error_setup_and_static_files_stay_reachable()
    {
        using var f = new TestWebFactory();
        var c = f.CreateNoRedirectClient();

        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/Setup")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/Error")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/css/site.css")).StatusCode);
    }

    [Fact]
    public async Task Setup_creates_both_profiles_trimmed_and_redirects_home()
    {
        using var f = new TestWebFactory();
        var c = f.CreateNoRedirectClient();

        var response = await TestWebFactory.PostFormAsync(c, "/Setup", Names("  Alice ", "Bob"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", PathOf(response));
        var profiles = await ProfilesAsync(f);
        Assert.Equal("Alice", profiles.Single(p => p.Member == Member.A).DisplayName);
        Assert.Equal("Bob", profiles.Single(p => p.Member == Member.B).DisplayName);

        var home = await c.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
    }

    [Fact]
    public async Task Setup_is_closed_once_both_profiles_exist()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var get = await c.GetAsync("/Setup");
        Assert.Equal(HttpStatusCode.Redirect, get.StatusCode);
        Assert.Equal("/", PathOf(get));

        var post = await TestWebFactory.PostFormAsync(c, "/Setup", Names("Carol", "Dave"), tokenPage: "/Profils");
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.Equal("/", PathOf(post));
        var names = (await ProfilesAsync(f)).OrderBy(p => p.Member).Select(p => p.DisplayName).ToArray();
        Assert.Equal(["Alice", "Bob"], names);
    }

    [Theory]
    [InlineData("", "Bob")]
    [InlineData("Alice", "   ")]
    [InlineData("Alice", "alice")]
    [InlineData("Alice", " Alice ")]
    public async Task Setup_rejects_empty_or_identical_names_and_saves_nothing(string a, string b)
    {
        using var f = new TestWebFactory();
        var c = f.CreateNoRedirectClient();

        var response = await TestWebFactory.PostFormAsync(c, "/Setup", Names(a, b));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await ProfilesAsync(f));
    }

    [Fact]
    public async Task Setup_rejects_names_longer_than_50_characters()
    {
        using var f = new TestWebFactory();
        var c = f.CreateNoRedirectClient();

        var response = await TestWebFactory.PostFormAsync(c, "/Setup", Names(new string('x', 51), "Bob"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await ProfilesAsync(f));

        var ok = await TestWebFactory.PostFormAsync(c, "/Setup", Names(new string('x', 50), "Bob"));
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.Equal(2, (await ProfilesAsync(f)).Count);
    }

    [Fact]
    public async Task Profils_rename_shows_new_name_on_dashboard_and_is_nav_entry()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var form = await (await c.GetAsync("/Profils")).Content.ReadAsStringAsync();
        Assert.Contains("value=\"Alice\"", form);
        Assert.Contains("value=\"Bob\"", form);

        var response = await TestWebFactory.PostFormAsync(c, "/Profils", Names("Camille", " Bob "));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var profiles = await ProfilesAsync(f);
        Assert.Equal(2, profiles.Count);
        Assert.Equal("Camille", profiles.Single(p => p.Member == Member.A).DisplayName);

        var home = await (await c.GetAsync("/")).Content.ReadAsStringAsync();
        Assert.Contains(">Profils</a>", home);
        Assert.DoesNotContain("Se déconnecter", home);
        Assert.DoesNotContain("connecté", home);

        var incomes = await (await c.GetAsync("/Incomes/Edit")).Content.ReadAsStringAsync();
        Assert.Contains("Camille", incomes);
        Assert.DoesNotContain(">Alice<", incomes);
    }

    [Fact]
    public async Task Profils_rejects_identical_or_empty_names_and_keeps_old_ones()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();

        var same = await TestWebFactory.PostFormAsync(c, "/Profils", Names("Zoé", "Zoé"));
        var empty = await TestWebFactory.PostFormAsync(c, "/Profils", Names("", "Bob"));

        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        var names = (await ProfilesAsync(f)).OrderBy(p => p.Member).Select(p => p.DisplayName).ToArray();
        Assert.Equal(["Alice", "Bob"], names);
    }

    [Fact]
    public async Task Migrations_create_profiles_and_drop_identity_tables_on_fresh_database()
    {
        var path = Path.Combine(Path.GetTempPath(), $"profiles-mig-{Guid.NewGuid():N}.db");
        try
        {
            await using (var db = new BudgetDbContext(
                new DbContextOptionsBuilder<BudgetDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options))
                await db.Database.MigrateAsync();

            using var connection = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
            connection.Open();
            long Count(string name)
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $n";
                cmd.Parameters.AddWithValue("$n", name);
                return (long)cmd.ExecuteScalar()!;
            }
            Assert.Equal(1, Count("Profiles"));
            Assert.Equal(0, Count("AspNetUsers"));
            Assert.Equal(0, Count("AspNetRoles"));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (var x in new[] { path, path + "-wal", path + "-shm" })
                if (File.Exists(x)) File.Delete(x);
        }
    }

    [Fact]
    public async Task Migration_keeps_first_names_of_existing_accounts()
    {
        var path = Path.Combine(Path.GetTempPath(), $"profiles-carry-{Guid.NewGuid():N}.db");
        try
        {
            await using (var db = new BudgetDbContext(
                new DbContextOptionsBuilder<BudgetDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options))
            {
                var migrator = db.GetService<IMigrator>();
                await migrator.MigrateAsync("20261126161006_Initial");
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO AspNetUsers (Id, DisplayName, Member, AccessFailedCount, EmailConfirmed, LockoutEnabled, PhoneNumberConfirmed, TwoFactorEnabled) VALUES " +
                    "('1', 'Alice', 0, 0, 0, 0, 0, 0), ('2', ' Bob ', 1, 0, 0, 0, 0, 0)");
                await migrator.MigrateAsync();

                var profiles = await db.Profiles.AsNoTracking().OrderBy(p => p.Member).ToListAsync();
                Assert.Equal(["Alice", "Bob"], profiles.Select(p => p.DisplayName).ToArray());
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (var x in new[] { path, path + "-wal", path + "-shm" })
                if (File.Exists(x)) File.Delete(x);
        }
    }

    [Fact]
    public async Task Accounts_migration_defaults_existing_rows_to_common_account()
    {
        var path = Path.Combine(Path.GetTempPath(), $"accounts-mig-{Guid.NewGuid():N}.db");
        try
        {
            await using (var db = new BudgetDbContext(
                new DbContextOptionsBuilder<BudgetDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options))
            {
                var migrator = db.GetService<IMigrator>();
                await migrator.MigrateAsync("20261202104707_LocalProfiles");
                await db.Database.ExecuteSqlRawAsync("INSERT INTO Categories (Id, Name) VALUES (1, 'Cat')");
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO RecurringExpenses (Label, CategoryId, Amount, PeriodMonths, Start) VALUES ('Loyer', 1, '100', 1, '2026-01')");
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO ExceptionalExpenses (Month, Label, CategoryId, Amount) VALUES ('2026-02', 'Resto', 1, '50')");
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO Contributions (Member, Month, Planned) VALUES (0, '2026-02', '500')");
                await migrator.MigrateAsync();

                var rec = await db.RecurringExpenses.AsNoTracking().SingleAsync();
                Assert.Equal(Account.Common, rec.Account);
                Assert.False(rec.IsHousehold);
                var exc = await db.ExceptionalExpenses.AsNoTracking().SingleAsync();
                Assert.Equal(Account.Common, exc.Account);
                Assert.False(exc.IsHousehold);
                var con = await db.Contributions.AsNoTracking().SingleAsync();
                Assert.Equal(0m, con.Extra);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (var x in new[] { path, path + "-wal", path + "-shm" })
                if (File.Exists(x)) File.Delete(x);
        }
    }

    [Fact]
    public async Task Setup_page_renders_on_empty_database()
    {
        using var f = new TestWebFactory();
        var response = await f.CreateNoRedirectClient().GetAsync("/Setup");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Member_is_unique_in_profiles()
    {
        using var f = new TestWebFactory();
        await f.SeedProfilesAsync();
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BudgetDbContext>();
        db.Profiles.Add(new Profile { Member = Member.A, DisplayName = "Autre" });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Profils_IsExplained()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var html = WebUtility.HtmlDecode(await (await c.GetAsync("/Profils")).Content.ReadAsStringAsync());
        Assert.Contains("<title>Profils du foyer", html);
        Assert.Contains("Profils du foyer</h1>", html);
        Assert.Contains("bf-banner", html);
        Assert.Contains("son compte personnel", html);
        Assert.Contains("Changer un prénom ne modifie aucune donnée", html);
        Assert.Contains("restent sur cet ordinateur", html);
        Assert.Contains("Prénom de la première personne", html);
        Assert.Contains("Prénom de la deuxième personne", html);
    }

    [Fact]
    public async Task Setup_IsExplained()
    {
        using var f = new TestWebFactory();
        var html = WebUtility.HtmlDecode(await (await f.CreateNoRedirectClient().GetAsync("/Setup")).Content.ReadAsStringAsync());
        Assert.Contains("<title>Bienvenue", html);
        Assert.Contains("Bienvenue dans Budget foyer</h1>", html);
        Assert.Contains("bf-banner", html);
        Assert.Contains("compte commun", html);
        Assert.Contains("Ensuite", html);
        foreach (var step in new[] { "Revenus", "Dépenses habituelles", "Contributions", "solde de départ" })
            Assert.Contains(step, html);
        Assert.Contains("modifiables plus tard dans Profils", html);
        Assert.Contains("restent sur cet ordinateur", html);
    }
}
