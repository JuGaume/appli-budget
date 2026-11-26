using BudgetFoyer.Data;
using BudgetFoyer.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

public sealed class DeploymentTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"deploy-test-{Guid.NewGuid():N}");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private sealed class DirectoryFactory(string connectionString) : Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder.UseSetting("ConnectionStrings:Budget", connectionString);
    }

    [Fact]
    public async Task Startup_creates_missing_data_directory_migrates_and_serves_health()
    {
        var dbPath = Path.Combine(_root, "not", "yet", "there", "budget.db");
        Assert.False(Directory.Exists(Path.GetDirectoryName(dbPath)));

        using var factory = new DirectoryFactory($"Data Source={dbPath}");
        var response = await factory.CreateClient().GetAsync("/health");

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.True(File.Exists(dbPath));
        SqliteConnection.ClearAllPools();
        using var connection = new SqliteConnection($"Data Source={dbPath};Mode=ReadOnly;Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'Categories'";
        Assert.Equal(1L, command.ExecuteScalar());
    }

    [Fact]
    public async Task Data_protection_keys_are_persisted_next_to_the_database()
    {
        var dbPath = Path.Combine(_root, "data", "budget.db");
        using var factory = new DirectoryFactory($"Data Source={dbPath}");
        // The login page issues an antiforgery token, which forces creation of a key.
        var response = await factory.CreateClient().GetAsync("/Login");
        Assert.True(response.IsSuccessStatusCode);

        var keys = Path.Combine(_root, "data", "keys");
        Assert.True(Directory.Exists(keys));
        Assert.NotEmpty(Directory.GetFiles(keys, "key-*.xml"));
    }

    [Fact]
    public async Task Relative_data_source_resolves_under_content_root()
    {
        var relative = Path.Combine($"deploy-test-{Guid.NewGuid():N}", "x.db");
        using var factory = new DirectoryFactory($"Data Source={relative}");
        await factory.CreateClient().GetAsync("/health");
        var contentRoot = factory.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath;
        var expected = Path.Combine(contentRoot, relative);
        try
        {
            Assert.True(File.Exists(expected), $"Base attendue sous la racine de contenu : {expected}");
            Assert.False(File.Exists(Path.GetFullPath(relative)) && Path.GetFullPath(relative) != expected);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            var dir = Path.GetDirectoryName(expected)!;
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Resolve_keeps_absolute_paths_and_anchors_relative_ones()
    {
        var abs = Path.Combine(_root, "a.db");
        Assert.Equal(abs, DatabasePath.Resolve($"Data Source={abs}", "/srv/app").FullPath);
        Assert.Equal(Path.GetFullPath("data/x.db", "/srv/app"), DatabasePath.Resolve("Data Source=data/x.db", "/srv/app").FullPath);
        Assert.Throws<InvalidOperationException>(() => DatabasePath.Resolve("Mode=ReadOnly", "/srv/app"));
    }

    private static IConfiguration Config(string dbPath, string? passphrase) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Budget"] = $"Data Source={dbPath}",
            ["Backup:Passphrase"] = passphrase
        }).Build();

    [Fact]
    public async Task Restore_command_restores_a_backup_and_reports_success()
    {
        Directory.CreateDirectory(_root);
        var source = Path.Combine(_root, "source.db");
        await using (var db = new BudgetDbContext(
            new DbContextOptionsBuilder<BudgetDbContext>().UseSqlite($"Data Source={source}").Options))
            await db.Database.MigrateAsync();
        SqliteConnection.ClearAllPools();
        const string pass = "phrase-secrete-de-test";
        var backup = await new BackupService(source, Path.Combine(_root, "bk"), pass).CreateAsync();

        var target = Path.Combine(_root, "data", "restored.db");
        var output = new StringWriter();
        var code = await RestoreCommand.RunAsync(["restore", backup], Config(target, pass), _root, output);

        Assert.Equal(0, code);
        Assert.True(File.Exists(target));
        Assert.Contains("Restauration terminée", output.ToString());
        Assert.DoesNotContain(pass, output.ToString());
    }

    [Fact]
    public async Task Restore_command_fails_with_exit_1_and_never_prints_the_passphrase()
    {
        Directory.CreateDirectory(_root);
        var bogus = Path.Combine(_root, "bogus.bak");
        await File.WriteAllBytesAsync(bogus, new byte[200]);
        const string pass = "phrase-secrete-de-test";
        var output = new StringWriter();

        var code = await RestoreCommand.RunAsync(["restore", bogus], Config(Path.Combine(_root, "t.db"), pass), _root, output);

        Assert.Equal(1, code);
        Assert.Contains("Échec", output.ToString());
        Assert.DoesNotContain(pass, output.ToString());
        Assert.False(File.Exists(Path.Combine(_root, "t.db")));
    }

    [Fact]
    public void Is_restore_detects_first_argument()
    {
        Assert.True(RestoreCommand.IsRestore(["restore", "f.bak"]));
        Assert.False(RestoreCommand.IsRestore([]));
        Assert.False(RestoreCommand.IsRestore(["--urls", "x"]));
    }
}
