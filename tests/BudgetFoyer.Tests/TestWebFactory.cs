using System.Text.RegularExpressions;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

/// <summary>
/// WebApplicationFactory with its own temporary SQLite file (deleted on dispose).
/// Use <see cref="CreateClientWithProfilesAsync"/> to get a client once both profiles exist.
/// </summary>
public sealed class TestWebFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"budget-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.UseSetting("ConnectionStrings:Budget", $"Data Source={_dbPath}");

    public HttpClient CreateNoRedirectClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

    /// <summary>Seeds the two profiles directly in the database (A = Alice, B = Bob).</summary>
    public async Task SeedProfilesAsync(string nameA = "Alice", string nameB = "Bob")
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<BudgetRepository>().SaveProfilesAsync(nameA, nameB);
    }

    /// <summary>Returns a client (no auto redirect) once both profiles exist (Alice and Bob).</summary>
    public async Task<HttpClient> CreateClientWithProfilesAsync()
    {
        await SeedProfilesAsync();
        return CreateNoRedirectClient();
    }

    /// <summary>GETs the page (or <paramref name="tokenPage"/>) to obtain the antiforgery token, then POSTs the form.</summary>
    public static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client, string url, Dictionary<string, string> fields, string? tokenPage = null)
    {
        var page = await client.GetAsync(tokenPage ?? url);
        var html = await page.Content.ReadAsStringAsync();
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        if (match.Success) fields["__RequestVerificationToken"] = match.Groups[1].Value;
        return await client.PostAsync(url, new FormUrlEncodedContent(fields));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        SqliteConnection.ClearAllPools();
        foreach (var f in new[] { _dbPath, _dbPath + "-wal", _dbPath + "-shm" })
            if (File.Exists(f)) File.Delete(f);
    }
}
