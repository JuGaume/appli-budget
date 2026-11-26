using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;

namespace BudgetFoyer.Tests;

/// <summary>
/// WebApplicationFactory with its own temporary SQLite file (deleted on dispose).
/// Use <see cref="CreateAuthenticatedClientAsync"/> to get a client already logged in.
/// </summary>
public sealed class TestWebFactory : WebApplicationFactory<Program>
{
    public const string Password = "motdepasse-test-1";

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"budget-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.UseSetting("ConnectionStrings:Budget", $"Data Source={_dbPath}");

    public HttpClient CreateNoRedirectClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

    /// <summary>Creates both accounts (alice = A, bob = B) through /Setup.</summary>
    public async Task SeedAccountsAsync()
    {
        var client = CreateNoRedirectClient();
        await PostFormAsync(client, "/Setup", new() { ["UserName"] = "alice", ["DisplayName"] = "Alice", ["Password"] = Password });
        await PostFormAsync(client, "/Setup", new() { ["UserName"] = "bob", ["DisplayName"] = "Bob", ["Password"] = Password });
    }

    /// <summary>Returns a client (cookies kept, no auto redirect) logged in as the given user; seeds accounts if needed.</summary>
    public async Task<HttpClient> CreateAuthenticatedClientAsync(string userName = "alice")
    {
        await SeedAccountsAsync();
        var client = CreateNoRedirectClient();
        var response = await PostFormAsync(client, "/Login", new() { ["UserName"] = userName, ["Password"] = Password });
        if (response.StatusCode != HttpStatusCode.Redirect)
            throw new InvalidOperationException($"Login failed: {response.StatusCode}");
        return client;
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
