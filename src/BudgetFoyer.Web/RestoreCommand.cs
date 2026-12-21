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

        var backupFile = Path.GetFullPath(args[1]);
        try
        {
            var connectionString = configuration.GetConnectionString("Budget")
                ?? throw new InvalidOperationException("ConnectionStrings:Budget est absent.");
            var (_, dbPath) = DatabasePath.Resolve(connectionString, contentRoot);
            Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);

            // The backup directory is irrelevant for a restore but the service requires one.
            var service = new BackupService(dbPath, Path.GetDirectoryName(dbPath)!, passphrase);
            var copy = UniquePath(Path.Combine(Path.GetDirectoryName(dbPath)!,
                $"budget-avant-restauration-{DateTime.Now:yyyyMMdd-HHmmss}.db"));
            var kept = await service.RestoreAsync(backupFile, dbPath, keepCurrentAs: copy);
            if (kept is not null)
                await output.WriteLineAsync($"Base remplacée conservée : {kept}");
            await output.WriteLineAsync($"Restauration terminée : {dbPath}");
            return 0;
        }
        catch (Exception ex)
        {
            // Never echo the passphrase; none of these messages contain it.
            await output.WriteLineAsync($"Échec de la restauration : {Explain(ex, backupFile)}");
            return 1;
        }
    }

    private static string Explain(Exception ex, string backupFile) => ex switch
    {
        SafetyCopyException => $"impossible de copier la base actuelle avant de la remplacer ({ex.Message}). La base n'a pas été modifiée.",
        FileNotFoundException or DirectoryNotFoundException => $"fichier de sauvegarde introuvable ({backupFile}). La base n'a pas été modifiée.",
        // AES-GCM refuses the file as a whole: the passphrase and the file's integrity cannot be told apart.
        System.Security.Cryptography.CryptographicException =>
            "phrase secrète incorrecte, ou fichier de sauvegarde altéré ou incomplet. La base n'a pas été modifiée.",
        InvalidDataException => "ce fichier n'est pas une sauvegarde de l'application, ou il est incomplet. La base n'a pas été modifiée.",
        UnauthorizedAccessException => "accès refusé au fichier de sauvegarde ou au dossier de la base. La base n'a pas été modifiée.",
        _ => $"erreur inattendue ({ex.GetType().Name} - {ex.Message}).",
    };

    private static string UniquePath(string path)
    {
        var candidate = path;
        for (var i = 1; File.Exists(candidate); i++)
            candidate = Path.Combine(Path.GetDirectoryName(path)!, $"{Path.GetFileNameWithoutExtension(path)}-{i}{Path.GetExtension(path)}");
        return candidate;
    }
}
