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
        // The setup page issues an antiforgery token, which forces creation of a key.
        var response = await factory.CreateClient().GetAsync("/Setup");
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
        Assert.DoesNotContain("Base remplacée conservée", output.ToString());   // rien à conserver
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(target)!, "budget-avant-restauration-*"));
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

    private async Task<string> MakeBackupAsync(string pass)
    {
        Directory.CreateDirectory(_root);
        var source = Path.Combine(_root, "source.db");
        await using (var db = new BudgetDbContext(
            new DbContextOptionsBuilder<BudgetDbContext>().UseSqlite($"Data Source={source}").Options))
            await db.Database.MigrateAsync();
        SqliteConnection.ClearAllPools();
        return await new BackupService(source, Path.Combine(_root, "bk"), pass).CreateAsync();
    }

    [Theory]
    [InlineData("wrong-passphrase")]
    [InlineData("tampered")]
    [InlineData("truncated")]
    public async Task Restore_command_explains_a_rejected_backup_in_plain_french(string scenario)
    {
        const string pass = "phrase-secrete-de-test";
        var backup = await MakeBackupAsync(pass);
        var used = pass;
        if (scenario == "wrong-passphrase") used = "une-autre-phrase-secrete";
        if (scenario == "tampered")
        {
            var bytes = await File.ReadAllBytesAsync(backup);
            bytes[^10] ^= 0xFF;
            await File.WriteAllBytesAsync(backup, bytes);
        }
        if (scenario == "truncated")
        {
            var bytes = await File.ReadAllBytesAsync(backup);
            await File.WriteAllBytesAsync(backup, bytes[..(bytes.Length / 2)]);
        }
        var target = Path.Combine(_root, "t.db");
        await File.WriteAllTextAsync(target, "base actuelle");
        var output = new StringWriter();

        var code = await RestoreCommand.RunAsync(["restore", backup], Config(target, used), _root, output);

        var text = output.ToString();
        Assert.Equal(1, code);
        Assert.Contains("phrase secrète incorrecte, ou fichier de sauvegarde altéré ou incomplet", text);
        Assert.Contains("La base n'a pas été modifiée.", text);
        Assert.DoesNotContain("Exception", text);
        Assert.DoesNotContain("authentication tag", text);
        Assert.Equal("base actuelle", await File.ReadAllTextAsync(target));
    }

    [Fact]
    public async Task Restore_command_keeps_the_replaced_database_next_to_it_and_says_where()
    {
        const string pass = "phrase-secrete-de-test";
        var backup = await MakeBackupAsync(pass);
        var dataDir = Path.Combine(_root, "data");
        Directory.CreateDirectory(dataDir);
        var target = Path.Combine(dataDir, "budget.db");
        await File.WriteAllTextAsync(target, "base actuelle");

        var output = new StringWriter();
        var first = await RestoreCommand.RunAsync(["restore", backup], Config(target, pass), _root, output);
        await File.WriteAllTextAsync(target, "deuxième base");
        var second = await RestoreCommand.RunAsync(["restore", backup], Config(target, pass), _root, output);

        Assert.Equal((0, 0), (first, second));
        var copies = Directory.GetFiles(dataDir, "budget-avant-restauration-*.db").Order().ToArray();
        Assert.Equal(2, copies.Length);   // deux restaurations dans la même seconde : deux noms distincts
        Assert.Equal(["base actuelle", "deuxième base"], copies.Select(File.ReadAllText).Order());
        foreach (var c in copies) Assert.Contains($"Base remplacée conservée : {c}", output.ToString());
    }

    [Fact]
    public async Task Restore_command_says_when_the_backup_file_is_missing()
    {
        Directory.CreateDirectory(_root);
        var missing = Path.Combine(_root, "absent.bak");
        var output = new StringWriter();

        var code = await RestoreCommand.RunAsync(["restore", missing], Config(Path.Combine(_root, "t.db"), "phrase-secrete-de-test"), _root, output);

        Assert.Equal(1, code);
        Assert.Contains($"fichier de sauvegarde introuvable ({missing})", output.ToString());
        Assert.Contains("La base n'a pas été modifiée.", output.ToString());
        Assert.DoesNotContain("Exception", output.ToString());
    }

    [Fact]
    public async Task Restore_command_says_when_the_file_is_not_a_backup()
    {
        Directory.CreateDirectory(_root);
        var bogus = Path.Combine(_root, "photo.jpg");
        await File.WriteAllBytesAsync(bogus, new byte[200]);
        var output = new StringWriter();

        await RestoreCommand.RunAsync(["restore", bogus], Config(Path.Combine(_root, "t.db"), "phrase-secrete-de-test"), _root, output);

        Assert.Contains("ce fichier n'est pas une sauvegarde de l'application", output.ToString());
        Assert.DoesNotContain("Exception", output.ToString());
    }

    [Fact]
    public void Is_restore_detects_first_argument()
    {
        Assert.True(RestoreCommand.IsRestore(["restore", "f.bak"]));
        Assert.False(RestoreCommand.IsRestore([]));
        Assert.False(RestoreCommand.IsRestore(["--urls", "x"]));
    }
}
