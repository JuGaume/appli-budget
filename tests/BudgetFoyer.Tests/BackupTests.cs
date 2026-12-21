using System.Security.Cryptography;
using System.Text;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace BudgetFoyer.Tests;

public sealed class BackupTests : IDisposable
{
    private const string Passphrase = "phrase-secrete-de-test";
    private const string KnownLabel = "Nounou-Test-Label";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"backup-test-{Guid.NewGuid():N}");
    private readonly string _dbPath;
    private readonly string _backupDir;
    private readonly FakeTime _time = new(new DateTimeOffset(2026, 11, 26, 10, 0, 0, TimeSpan.Zero));

    public BackupTests()
    {
        Directory.CreateDirectory(_root);
        _dbPath = Path.Combine(_root, "budget.db");
        _backupDir = Path.Combine(_root, "backups");
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private sealed class FakeTime(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }

    private BackupService NewService(string? passphrase = null) =>
        new(_dbPath, _backupDir, passphrase ?? Passphrase, timeProvider: _time);

    private static BudgetDbContext OpenDb(string path) =>
        new(new DbContextOptionsBuilder<BudgetDbContext>().UseSqlite($"Data Source={path}").Options);

    private static async Task SeedAsync(string path, string label)
    {
        await using var db = OpenDb(path);
        await db.Database.MigrateAsync();
        var repo = new BudgetRepository(db);
        await repo.SeedCategoriesAsync();
        var cat = (await repo.GetCategoriesAsync())[0].Id;
        await repo.AddAsync(new RecurringExpense
        {
            Label = label, CategoryId = cat, Amount = 42.5m, Start = new YearMonth(2026, 1)
        });
        SqliteConnection.ClearAllPools();
    }

    private static async Task<List<string>> LabelsAsync(string path)
    {
        await using var db = OpenDb(path);
        var labels = await db.RecurringExpenses.Select(r => r.Label).ToListAsync();
        SqliteConnection.ClearAllPools();
        return labels;
    }

    [Fact]
    public async Task Create_then_restore_returns_same_rows()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var file = await NewService().CreateAsync();

        var target = Path.Combine(_root, "restored.db");
        await NewService().RestoreAsync(file, target);

        Assert.Equal([KnownLabel], await LabelsAsync(target));
    }

    [Fact]
    public async Task Restore_with_wrong_passphrase_throws_and_leaves_target_untouched()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var file = await NewService().CreateAsync();

        var target = Path.Combine(_root, "target.db");
        await File.WriteAllBytesAsync(target, [1, 2, 3, 4, 5]);

        await Assert.ThrowsAnyAsync<CryptographicException>(() =>
            NewService("mauvaise-phrase-secrete").RestoreAsync(file, target));

        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, await File.ReadAllBytesAsync(target));
        Assert.False(File.Exists(target + ".restore-tmp"));
    }

    [Fact]
    public async Task Backup_file_does_not_contain_plaintext_values()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var bytes = await File.ReadAllBytesAsync(await NewService().CreateAsync());

        Assert.Equal("BFB1", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.False(bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(KnownLabel)) >= 0);
        Assert.False(bytes.AsSpan().IndexOf("SQLite format 3"u8) >= 0);
    }

    [Fact]
    public async Task Truncated_file_throws_and_leaves_target_untouched()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var file = await NewService().CreateAsync();
        var bytes = await File.ReadAllBytesAsync(file);

        var target = Path.Combine(_root, "target.db");
        await File.WriteAllBytesAsync(target, [9, 9, 9]);

        foreach (var length in new[] { 0, 10, 40, bytes.Length - 1 })
        {
            var cut = Path.Combine(_root, $"cut-{length}.bak");
            await File.WriteAllBytesAsync(cut, bytes[..length]);
            await Assert.ThrowsAnyAsync<Exception>(() => NewService().RestoreAsync(cut, target));
        }

        Assert.Equal(new byte[] { 9, 9, 9 }, await File.ReadAllBytesAsync(target));
    }

    [Fact]
    public async Task Wrong_magic_is_rejected()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var bytes = await File.ReadAllBytesAsync(await NewService().CreateAsync());
        bytes[0] = (byte)'X';
        var bad = Path.Combine(_root, "bad.bak");
        await File.WriteAllBytesAsync(bad, bytes);

        var target = Path.Combine(_root, "target.db");
        await Assert.ThrowsAnyAsync<Exception>(() => NewService().RestoreAsync(bad, target));
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task Stored_iterations_below_floor_are_rejected()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var bytes = await File.ReadAllBytesAsync(await NewService().CreateAsync());
        BitConverter.GetBytes(1000).CopyTo(bytes, 4);
        var bad = Path.Combine(_root, "weak.bak");
        await File.WriteAllBytesAsync(bad, bytes);

        await Assert.ThrowsAnyAsync<Exception>(() => NewService().RestoreAsync(bad, Path.Combine(_root, "t.db")));
    }

    [Fact]
    public void Constructor_rejects_iterations_below_production_floor()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new BackupService(_dbPath, _backupDir, Passphrase, iterations: 599_999));
    }

    [Fact]
    public async Task Create_leaves_no_tmp_or_plaintext_in_backup_dir()
    {
        await SeedAsync(_dbPath, KnownLabel);
        await NewService().CreateAsync();

        var file = Assert.Single(Directory.GetFiles(_backupDir));
        Assert.EndsWith(".bak", file);
        Assert.Empty(Directory.GetFiles(_backupDir, "*.tmp"));
    }

    [Fact]
    public async Task Rotation_keeps_the_30_newest()
    {
        await SeedAsync(_dbPath, KnownLabel);
        Directory.CreateDirectory(_backupDir);
        for (var i = 1; i <= 34; i++)
            await File.WriteAllTextAsync(Path.Combine(_backupDir, $"budget-20200101-0000{i:00}.bak"), "x");
        var other = Path.Combine(_backupDir, "notes.txt");
        await File.WriteAllTextAsync(other, "keep me");

        var created = await NewService().CreateAsync();

        var baks = Directory.GetFiles(_backupDir, "budget-*.bak");
        Assert.Equal(30, baks.Length);
        Assert.Contains(created, baks);
        Assert.True(File.Exists(other));
        Assert.False(File.Exists(Path.Combine(_backupDir, "budget-20200101-000001.bak")));
    }

    [Fact]
    public async Task Two_backups_in_the_same_second_do_not_collide()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var a = await NewService().CreateAsync();
        var b = await NewService().CreateAsync();
        Assert.NotEqual(a, b);
        Assert.Equal(2, Directory.GetFiles(_backupDir, "*.bak").Length);
    }

    [Fact]
    public async Task Stale_vacuum_files_next_to_the_db_are_deleted_and_none_remain()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var stale = Path.Combine(_root, ".budget-vacuum-deadbeef.tmp");
        var unrelated = Path.Combine(_root, "keep.tmp");
        await File.WriteAllTextAsync(stale, "plaintext leftovers");
        await File.WriteAllTextAsync(unrelated, "x");

        await NewService().CreateAsync();

        Assert.False(File.Exists(stale));
        Assert.True(File.Exists(unrelated));
        Assert.Empty(Directory.GetFiles(_root, ".budget-vacuum-*.tmp"));
    }

    [Fact]
    public async Task Restore_removes_stale_wal_and_shm_and_leaves_no_side_files()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var file = await NewService().CreateAsync();
        var target = Path.Combine(_root, "target.db");
        await File.WriteAllBytesAsync(target, [1, 2, 3]);
        await File.WriteAllBytesAsync(target + "-wal", [4]);
        await File.WriteAllBytesAsync(target + "-shm", [5]);

        await NewService().RestoreAsync(file, target);

        Assert.False(File.Exists(target + "-wal"));
        Assert.False(File.Exists(target + "-shm"));
        Assert.Equal([KnownLabel], await LabelsAsync(target));
        Assert.Equal("target.db", Path.GetFileName(Assert.Single(Directory.GetFiles(_root, "target.db*"))));
    }

    [Fact]
    public async Task Restore_keeps_a_copy_of_the_database_it_replaces()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var file = await NewService().CreateAsync();
        var target = Path.Combine(_root, "target.db");
        await SeedAsync(target, "Ancienne-donnee");
        var copy = Path.Combine(_root, "avant.db");

        var kept = await NewService().RestoreAsync(file, target, keepCurrentAs: copy);

        Assert.Equal(copy, kept);
        Assert.Equal(["Ancienne-donnee"], await LabelsAsync(copy));
        Assert.Equal([KnownLabel], await LabelsAsync(target));
    }

    [Fact]
    public async Task Copy_before_restore_includes_changes_still_in_the_wal_journal()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var file = await NewService().CreateAsync();

        // Simulate a crash: the last change exists only in the -wal file.
        var live = Path.Combine(_root, "live.db");
        await SeedAsync(live, "Avant-crash");
        var crashed = Path.Combine(_root, "crashed.db");
        using (var c = new SqliteConnection($"Data Source={live};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0; UPDATE RecurringExpenses SET Label='Seulement-dans-le-wal';";
            cmd.ExecuteNonQuery();
            File.Copy(live, crashed);
            File.Copy(live + "-wal", crashed + "-wal");
        }
        var copy = Path.Combine(_root, "avant.db");

        await NewService().RestoreAsync(file, crashed, keepCurrentAs: copy);

        Assert.Equal(["Seulement-dans-le-wal"], await LabelsAsync(copy));
        Assert.False(File.Exists(copy + "-wal"));
    }

    [Fact]
    public async Task An_unreadable_current_database_is_copied_as_is()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var file = await NewService().CreateAsync();
        var target = Path.Combine(_root, "abime.db");
        await File.WriteAllBytesAsync(target, [1, 2, 3]);
        var copy = Path.Combine(_root, "avant.db");

        await NewService().RestoreAsync(file, target, keepCurrentAs: copy);

        Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(copy));
        Assert.Equal([KnownLabel], await LabelsAsync(target));
    }

    [Fact]
    public async Task No_copy_is_made_when_the_backup_is_rejected_or_the_target_is_missing()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var file = await NewService().CreateAsync();
        var target = Path.Combine(_root, "target.db");
        await SeedAsync(target, "Ancienne-donnee");
        var copy = Path.Combine(_root, "avant.db");

        await Assert.ThrowsAnyAsync<CryptographicException>(() =>
            NewService("mauvaise-phrase-secrete").RestoreAsync(file, target, keepCurrentAs: copy));
        Assert.False(File.Exists(copy));

        var fresh = Path.Combine(_root, "neuve.db");
        Assert.Null(await NewService().RestoreAsync(file, fresh, keepCurrentAs: copy));
        Assert.False(File.Exists(copy));
    }

    [Fact]
    public async Task Restore_is_cancelled_when_the_copy_cannot_be_written()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var file = await NewService().CreateAsync();
        var target = Path.Combine(_root, "target.db");
        await SeedAsync(target, "Ancienne-donnee");
        var copy = Path.Combine(_root, "dossier-absent", "avant.db");

        await Assert.ThrowsAsync<SafetyCopyException>(() => NewService().RestoreAsync(file, target, keepCurrentAs: copy));

        Assert.Equal(["Ancienne-donnee"], await LabelsAsync(target));
    }

    [Fact]
    public async Task Restore_puts_wal_and_shm_back_when_the_move_fails()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var file = await NewService().CreateAsync();
        // A non-empty directory at the target path makes File.Move fail.
        var target = Path.Combine(_root, "blocked.db");
        Directory.CreateDirectory(target);
        await File.WriteAllTextAsync(Path.Combine(target, "x"), "x");
        await File.WriteAllBytesAsync(target + "-wal", [4]);
        await File.WriteAllBytesAsync(target + "-shm", [5]);

        await Assert.ThrowsAnyAsync<Exception>(() => NewService().RestoreAsync(file, target));

        Assert.Equal(new byte[] { 4 }, await File.ReadAllBytesAsync(target + "-wal"));
        Assert.Equal(new byte[] { 5 }, await File.ReadAllBytesAsync(target + "-shm"));
        Assert.Empty(Directory.GetFiles(_root, "*.restore-*"));
    }

    [Fact]
    public async Task Tampered_in_range_iterations_fail_authentication_and_leave_target_untouched()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var bytes = await File.ReadAllBytesAsync(await NewService().CreateAsync());
        BitConverter.GetBytes(BackupService.MinIterations + 1).CopyTo(bytes, 4);
        var bad = Path.Combine(_root, "iter.bak");
        await File.WriteAllBytesAsync(bad, bytes);
        var target = Path.Combine(_root, "target.db");
        await File.WriteAllBytesAsync(target, [7, 7]);

        await Assert.ThrowsAnyAsync<CryptographicException>(() => NewService().RestoreAsync(bad, target));

        Assert.Equal(new byte[] { 7, 7 }, await File.ReadAllBytesAsync(target));
    }

    [Fact]
    public async Task Flipped_salt_byte_fails_authentication()
    {
        await SeedAsync(_dbPath, KnownLabel);
        var bytes = await File.ReadAllBytesAsync(await NewService().CreateAsync());
        bytes[8] ^= 0x01;
        var bad = Path.Combine(_root, "salt.bak");
        await File.WriteAllBytesAsync(bad, bytes);

        await Assert.ThrowsAnyAsync<CryptographicException>(() =>
            NewService().RestoreAsync(bad, Path.Combine(_root, "t.db")));
    }
}
