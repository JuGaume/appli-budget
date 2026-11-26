using BudgetFoyer.Data;

namespace BudgetFoyer.Web;

/// <summary>
/// <c>BudgetFoyer.Web restore &lt;backupFile&gt;</c>: restores an encrypted backup without starting the web host.
/// The application must be stopped first.
/// </summary>
public static class RestoreCommand
{
    public static bool IsRestore(string[] args) => args.Length > 0 && args[0] == "restore";

    public static async Task<int> RunAsync(string[] args, IConfiguration configuration, string contentRoot, TextWriter output)
    {
        if (args.Length != 2)
        {
            await output.WriteLineAsync("Usage : BudgetFoyer.Web restore <fichier-de-sauvegarde>");
            return 1;
        }

        var passphrase = configuration["Backup:Passphrase"];
        if (string.IsNullOrEmpty(passphrase))
            passphrase = Environment.GetEnvironmentVariable("BUDGET_BACKUP_PASSPHRASE");
        if (string.IsNullOrEmpty(passphrase))
        {
            await output.WriteLineAsync("Échec de la restauration : phrase secrète absente (Backup:Passphrase ou BUDGET_BACKUP_PASSPHRASE).");
            return 1;
        }

        try
        {
            var connectionString = configuration.GetConnectionString("Budget")
                ?? throw new InvalidOperationException("ConnectionStrings:Budget est absent.");
            var (_, dbPath) = DatabasePath.Resolve(connectionString, contentRoot);
            Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);

            // The backup directory is irrelevant for a restore but the service requires one.
            var service = new BackupService(dbPath, Path.GetDirectoryName(dbPath)!, passphrase);
            await service.RestoreAsync(Path.GetFullPath(args[1]), dbPath);
            await output.WriteLineAsync($"Restauration terminée : {dbPath}");
            return 0;
        }
        catch (Exception ex)
        {
            // Never echo the passphrase; the exception messages do not contain it.
            await output.WriteLineAsync($"Échec de la restauration : {ex.GetType().Name} - {ex.Message}");
            return 1;
        }
    }
}
