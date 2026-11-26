using System.Net;

namespace BudgetFoyer.Tests;

public class AuthTests
{
    private static Dictionary<string, string> Account(string user, string password = TestWebFactory.Password) =>
        new() { ["UserName"] = user, ["DisplayName"] = user, ["Password"] = password };

    private static string PathOf(HttpResponseMessage r)
    {
        var loc = r.Headers.Location!;
        return loc.IsAbsoluteUri ? loc.AbsolutePath : loc.OriginalString.Split('?')[0];
    }

    [Fact]
    public async Task Anonymous_without_accounts_is_redirected_to_setup()
    {
        using var factory = new TestWebFactory();
        var response = await factory.CreateNoRedirectClient().GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Setup", PathOf(response));
    }

    [Fact]
    public async Task Setup_creates_two_accounts_then_redirects_to_login()
    {
        using var factory = new TestWebFactory();
        var client = factory.CreateNoRedirectClient();

        var first = await TestWebFactory.PostFormAsync(client, "/Setup", Account("alice"));
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        Assert.Equal("/Setup", PathOf(first));

        // still only one account: anonymous access goes to /Setup
        var home = await client.GetAsync("/");
        Assert.Equal("/Setup", PathOf(home));

        var second = await TestWebFactory.PostFormAsync(client, "/Setup", Account("bob"));
        Assert.Equal(HttpStatusCode.Redirect, second.StatusCode);
        Assert.Equal("/Login", PathOf(second));

        var home2 = await client.GetAsync("/");
        Assert.Equal("/Login", PathOf(home2));
    }

    [Fact]
    public async Task Setup_is_closed_once_two_accounts_exist()
    {
        using var factory = new TestWebFactory();
        await factory.SeedAccountsAsync();
        var client = factory.CreateNoRedirectClient();

        var get = await client.GetAsync("/Setup");
        Assert.Equal(HttpStatusCode.Redirect, get.StatusCode);
        Assert.Equal("/Login", PathOf(get));

        var post = await TestWebFactory.PostFormAsync(client, "/Setup", Account("carol"), tokenPage: "/Login");
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.Equal("/Login", PathOf(post));
    }

    [Fact]
    public async Task Short_password_is_rejected()
    {
        using var factory = new TestWebFactory();
        var client = factory.CreateNoRedirectClient();

        var response = await TestWebFactory.PostFormAsync(client, "/Setup", Account("alice", "court"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var home = await client.GetAsync("/Login");
        // no account was created: login page sends us to setup
        Assert.Equal(HttpStatusCode.Redirect, home.StatusCode);
        Assert.Equal("/Setup", PathOf(home));
    }

    [Fact]
    public async Task Wrong_password_and_unknown_user_give_same_generic_error()
    {
        using var factory = new TestWebFactory();
        await factory.SeedAccountsAsync();
        var client = factory.CreateNoRedirectClient();

        var wrong = await TestWebFactory.PostFormAsync(client, "/Login", Account("alice", "mauvais-mot-de-passe"));
        var unknown = await TestWebFactory.PostFormAsync(client, "/Login", Account("nobody", "mauvais-mot-de-passe"));

        Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
        var a = await wrong.Content.ReadAsStringAsync();
        var b = await unknown.Content.ReadAsStringAsync();
        Assert.Contains("Identifiant ou mot de passe incorrect.", a);
        Assert.Contains("Identifiant ou mot de passe incorrect.", b);
    }

    [Fact]
    public async Task Correct_login_grants_access_and_logout_revokes_it()
    {
        using var factory = new TestWebFactory();
        var client = await factory.CreateAuthenticatedClientAsync("alice");

        var home = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);

        var logout = await TestWebFactory.PostFormAsync(client, "/Logout", new(), tokenPage: "/");
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);

        var after = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, after.StatusCode);
        Assert.Equal("/Login", PathOf(after));
    }

    [Fact]
    public async Task Account_is_locked_after_five_failures()
    {
        using var factory = new TestWebFactory();
        await factory.SeedAccountsAsync();
        var client = factory.CreateNoRedirectClient();

        for (var i = 0; i < 5; i++)
            await TestWebFactory.PostFormAsync(client, "/Login", Account("alice", "mauvais-mot-de-passe"));

        var response = await TestWebFactory.PostFormAsync(client, "/Login", Account("alice"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Identifiant ou mot de passe incorrect.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Health_is_anonymous()
    {
        using var factory = new TestWebFactory();
        var response = await factory.CreateNoRedirectClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
