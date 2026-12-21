using System.Net;
using BudgetFoyer.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

/// <summary>L'état des sauvegardes est visible dans l'application, et l'accueil alerte en cas de problème.</summary>
public class BackupStatusTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly DateTimeOffset T0 = new(2026, 12, 21, 13, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Day = TimeSpan.FromHours(24);

    [Fact]
    public void Starts_pending_then_ok_after_a_success()
    {
        var clock = new Clock(T0);
        var s = new BackupStatus(clock);
        Assert.Equal(BackupHealth.Unknown, s.Current.Health);

        s.ReportStarted("/bk", Day, lastExisting: null);
        Assert.Equal(BackupHealth.Pending, s.Current.Health);
        Assert.False(s.Current.NeedsAttention);

        clock.Now = T0.AddMinutes(1);
        s.ReportSuccess();
        Assert.Equal(BackupHealth.Ok, s.Current.Health);
        Assert.Equal(T0.AddMinutes(1), s.Current.LastSuccess);
    }

    [Fact]
    public void A_failure_after_the_last_success_needs_attention_until_the_next_success()
    {
        var clock = new Clock(T0);
        var s = new BackupStatus(clock);
        s.ReportStarted("/bk", Day, null);
        s.ReportSuccess();
        clock.Now = T0.AddHours(24);
        s.ReportFailure();
        Assert.Equal(BackupHealth.Failed, s.Current.Health);
        Assert.True(s.Current.NeedsAttention);

        clock.Now = T0.AddHours(48);
        s.ReportSuccess();
        Assert.Equal(BackupHealth.Ok, s.Current.Health);
    }

    [Fact]
    public void No_success_for_more_than_two_intervals_is_late()
    {
        var clock = new Clock(T0);
        var s = new BackupStatus(clock);
        s.ReportStarted("/bk", Day, null);
        s.ReportSuccess();
        clock.Now = T0 + 2 * Day;
        Assert.Equal(BackupHealth.Ok, s.Current.Health);
        clock.Now = T0 + 2 * Day + TimeSpan.FromMinutes(1);
        Assert.Equal(BackupHealth.Late, s.Current.Health);
        Assert.True(s.Current.NeedsAttention);
    }

    [Fact]
    public void After_a_restart_an_old_backup_is_shown_without_raising_an_alarm()
    {
        var clock = new Clock(T0);
        var s = new BackupStatus(clock);
        s.ReportStarted("/bk", Day, lastExisting: T0.AddDays(-10));
        Assert.Equal(BackupHealth.Ok, s.Current.Health);
        Assert.Equal(T0.AddDays(-10), s.Current.LastSuccess);
    }

    [Fact]
    public void Misconfigured_needs_attention_and_disabled_does_not()
    {
        var s = new BackupStatus(new Clock(T0));
        s.ReportMisconfigured("/bk", "la phrase secrète est absente.");
        Assert.True(s.Current.NeedsAttention);
        s.ReportDisabled();
        Assert.False(s.Current.NeedsAttention);
    }

    [Fact]
    public void Describe_writes_dates_in_french()
    {
        var at = new DateTimeOffset(2026, 12, 21, 14, 5, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 21)));
        var text = BackupText.Describe(new BackupReport(BackupHealth.Ok, at, null, null, "/bk", Day));
        Assert.Equal("Dernière sauvegarde le 21 décembre 2026 à 14 h 05.", text);
        Assert.Equal("toutes les 24 heures", BackupText.Every(Day));
        Assert.Equal("toutes les heures", BackupText.Every(TimeSpan.FromHours(1)));
    }

    private static async Task<string> GetAsync(HttpClient c, string url) =>
        WebUtility.HtmlDecode(await c.GetStringAsync(url));

    [Fact]
    public async Task Home_has_no_alert_when_backups_are_fine_or_disabled()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        Assert.DoesNotContain("backup-alert", await GetAsync(c, "/"));   // disabled by default in tests

        f.Services.GetRequiredService<BackupStatus>().ReportStarted("/bk", Day, DateTimeOffset.UtcNow);
        Assert.DoesNotContain("backup-alert", await GetAsync(c, "/"));
        Assert.Contains("Dernière sauvegarde le ", await GetAsync(c, "/Profils"));
    }

    [Fact]
    public async Task Home_alerts_and_links_to_the_details_when_the_last_backup_failed()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var status = f.Services.GetRequiredService<BackupStatus>();
        status.ReportStarted("/bk", Day, null);
        status.ReportFailure();

        var home = await GetAsync(c, "/");
        Assert.Contains("id=\"backup-alert\"", home);
        Assert.Contains("La dernière sauvegarde a échoué le ", home);
        Assert.Contains("href=\"/Profils#sauvegardes\"", home);

        var profils = await GetAsync(c, "/Profils");
        Assert.Contains("id=\"sauvegardes\"", profils);
        Assert.Contains("Le détail de l'erreur est dans le journal du serveur.", profils);
        Assert.Contains("Dossier : <code>/bk</code>", profils);
    }

    [Fact]
    public async Task Profils_says_backups_are_disabled_when_no_directory_is_configured()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        Assert.Contains("Sauvegardes désactivées : aucun dossier de sauvegarde n'est configuré.", await GetAsync(c, "/Profils"));
    }

    [Fact]
    public async Task A_missing_passphrase_is_reported_by_the_running_service()
    {
        using var f = new TestWebFactory();
        var dir = Path.Combine(Path.GetTempPath(), $"bk-{Guid.NewGuid():N}");
        using var configured = f.WithWebHostBuilder(b => b
            .UseSetting("Backup:Directory", dir)
            .UseSetting("Backup:Passphrase", "trop-court"));
        await f.SeedProfilesAsync();
        var c = configured.CreateClient();

        var home = await GetAsync(c, "/");
        Assert.Contains("id=\"backup-alert\"", home);
        Assert.Contains("Sauvegardes arrêtées : la phrase secrète (BUDGET_BACKUP_PASSPHRASE) est absente ou fait moins de 12 caractères.", home);
    }
}
