using BudgetFoyer.Data;
using Microsoft.Data.Sqlite;

namespace BudgetFoyer.Web;

/// <summary>Configuration section <c>Backup</c>.</summary>
public sealed class BackupOptions
{
    public string Directory { get; set; } = "";
    public string Passphrase { get; set; } = "";
    public int IntervalHours { get; set; } = 24;
}

/// <summary>Writes an encrypted backup shortly after start, then every <c>Backup:IntervalHours</c>.</summary>
public sealed class BackupHostedService(
    IConfiguration configuration,
    IHostEnvironment environment,
    Microsoft.Extensions.Options.IOptions<BackupOptions> options,
    BackupStatus status,
    ILogger<BackupHostedService> logger) : BackgroundService
{
    internal const int MinPassphraseLength = 12;
    internal static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.Directory))
        {
            logger.LogInformation("Sauvegarde désactivée");
            status.ReportDisabled();
            return;
        }
        if (string.IsNullOrEmpty(o.Passphrase) || o.Passphrase.Length < MinPassphraseLength)
        {
            logger.LogWarning(
                "Sauvegarde non démarrée : la phrase secrète (Backup:Passphrase ou BUDGET_BACKUP_PASSPHRASE) est absente ou plus courte que {Min} caractères",
                MinPassphraseLength);
            status.ReportMisconfigured(o.Directory,
                $"la phrase secrète (BUDGET_BACKUP_PASSPHRASE) est absente ou fait moins de {MinPassphraseLength} caractères.");
            return;
        }

        var connectionString = configuration.GetConnectionString("Budget");
        string dbPath;
        try
        {
            dbPath = DatabasePath.Resolve(connectionString ?? "", environment.ContentRootPath).FullPath;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            logger.LogWarning("Sauvegarde non démarrée : chemin de la base introuvable");
            status.ReportMisconfigured(o.Directory, "le chemin de la base de données est introuvable.");
            return;
        }

        var service = new BackupService(dbPath, o.Directory, o.Passphrase);
        var interval = TimeSpan.FromHours(Math.Max(1, o.IntervalHours));
        status.ReportStarted(o.Directory, interval, NewestBackup(o.Directory));

        try
        {
            await Task.Delay(FirstDelay, stoppingToken);
            await RunOnceAsync(service);
            using var timer = new PeriodicTimer(interval);
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await RunOnceAsync(service);
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }

    private async Task RunOnceAsync(BackupService service)
    {
        try
        {
            var file = await service.CreateAsync();
            logger.LogInformation("Sauvegarde créée : {FileName}", Path.GetFileName(file));
            status.ReportSuccess();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Échec de la sauvegarde");
            status.ReportFailure();
        }
    }

    private static DateTimeOffset? NewestBackup(string directory)
    {
        try
        {
            if (!System.IO.Directory.Exists(directory)) return null;
            var newest = System.IO.Directory.GetFiles(directory, "budget-*.bak")
                .Select(File.GetLastWriteTimeUtc).DefaultIfEmpty().Max();
            return newest == default ? null : new DateTimeOffset(newest, TimeSpan.Zero);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
