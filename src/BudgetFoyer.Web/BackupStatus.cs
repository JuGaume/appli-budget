namespace BudgetFoyer.Web;

public enum BackupHealth
{
    /// <summary>The backup service has not reported yet (application starting).</summary>
    Unknown,
    /// <summary>No backup directory configured: backups are deliberately off.</summary>
    Disabled,
    /// <summary>A directory is configured but backups cannot run (passphrase missing or too short, database path).</summary>
    Misconfigured,
    /// <summary>Running, no backup yet.</summary>
    Pending,
    Ok,
    /// <summary>The latest attempt failed.</summary>
    Failed,
    /// <summary>No successful backup for more than two intervals.</summary>
    Late,
}

public sealed record BackupReport(
    BackupHealth Health,
    DateTimeOffset? LastSuccess,
    DateTimeOffset? LastFailure,
    string? Problem,
    string? Directory,
    TimeSpan Interval)
{
    public bool NeedsAttention => Health is BackupHealth.Misconfigured or BackupHealth.Failed or BackupHealth.Late;
}

/// <summary>What the backup service last did, shown in the application (singleton, thread-safe).</summary>
public sealed class BackupStatus(TimeProvider time)
{
    private readonly Lock _lock = new();
    private BackupHealth _configured = BackupHealth.Unknown;
    private string? _problem;
    private string? _directory;
    private TimeSpan _interval;
    private DateTimeOffset _startedAt;
    private DateTimeOffset? _lastSuccess;
    private DateTimeOffset? _lastFailure;

    public void ReportDisabled()
    {
        lock (_lock) _configured = BackupHealth.Disabled;
    }

    public void ReportMisconfigured(string directory, string problem)
    {
        lock (_lock) (_configured, _directory, _problem) = (BackupHealth.Misconfigured, directory, problem);
    }

    /// <param name="lastExisting">Time of the newest backup already in the directory (previous runs), if any.</param>
    public void ReportStarted(string directory, TimeSpan interval, DateTimeOffset? lastExisting)
    {
        lock (_lock)
        {
            (_configured, _directory, _interval, _problem) = (BackupHealth.Ok, directory, interval, null);
            _startedAt = time.GetUtcNow();
            _lastSuccess = lastExisting;
            _lastFailure = null;
        }
    }

    public void ReportSuccess()
    {
        lock (_lock) _lastSuccess = time.GetUtcNow();
    }

    public void ReportFailure()
    {
        lock (_lock) _lastFailure = time.GetUtcNow();
    }

    public BackupReport Current
    {
        get
        {
            lock (_lock)
            {
                var health = _configured;
                if (health == BackupHealth.Ok)
                {
                    // After a restart the clock starts again from the start time, so an old backup
                    // does not raise an alarm before the service has had a chance to run.
                    var reference = _lastSuccess is { } s && s > _startedAt ? s : _startedAt;
                    if (_lastFailure is { } f && (_lastSuccess is null || f > _lastSuccess)) health = BackupHealth.Failed;
                    else if (time.GetUtcNow() - reference > 2 * _interval) health = BackupHealth.Late;
                    else if (_lastSuccess is null) health = BackupHealth.Pending;
                }
                return new BackupReport(health, _lastSuccess, _lastFailure, _problem, _directory, _interval);
            }
        }
    }
}

/// <summary>French sentences describing a <see cref="BackupReport"/>.</summary>
public static class BackupText
{
    public static string When(DateTimeOffset at) =>
        TimeZoneInfo.ConvertTime(at, TimeZoneInfo.Local).ToString("'le' d MMMM yyyy 'à' H' h 'mm", Fr.Culture);

    public static string Describe(BackupReport r) => r.Health switch
    {
        BackupHealth.Disabled => "Sauvegardes désactivées : aucun dossier de sauvegarde n'est configuré.",
        BackupHealth.Misconfigured => $"Sauvegardes arrêtées : {r.Problem}",
        BackupHealth.Pending => "Aucune sauvegarde pour l'instant : la première sera faite dans une minute environ.",
        BackupHealth.Ok => $"Dernière sauvegarde {When(r.LastSuccess!.Value)}.",
        BackupHealth.Failed => $"La dernière sauvegarde a échoué {When(r.LastFailure!.Value)}."
            + (r.LastSuccess is { } s ? $" Dernière sauvegarde réussie {When(s)}." : " Aucune sauvegarde n'a encore réussi.")
            + " Le détail de l'erreur est dans le journal du serveur.",
        BackupHealth.Late => r.LastSuccess is { } s
            ? $"Aucune sauvegarde depuis {When(s)}."
            : "Aucune sauvegarde n'a encore été faite.",
        _ => "État des sauvegardes en cours de vérification.",
    };

    public static string Every(TimeSpan interval) =>
        interval.TotalHours == 1 ? "toutes les heures" : $"toutes les {interval.TotalHours:0} heures";
}
