using System.Net;
using System.Text.RegularExpressions;

namespace BudgetFoyer.Tests;

public class LayoutTests(TestWebFactory factory) : IClassFixture<TestWebFactory>
{
    [Fact]
    public async Task Layout_GroupsAndActiveState()
    {
        var client = await factory.CreateClientWithProfilesAsync();
        var html = await client.GetStringAsync("/Comptes?account=A");

        foreach (var text in new[] { "Accueil", "Comptes", "Dépenses", "Compte de Alice", "Totaux réels" })
            Assert.Contains(text, html);

        Assert.Matches(new Regex(@"<a[^>]*class=""[^""]*\bdropdown-toggle\b[^""]*\bactive\b[^""]*""[^>]*>\s*Comptes"), html);
        Assert.DoesNotMatch(new Regex(@"<a[^>]*\bactive\b[^>]*>\s*Accueil"), html);
        Assert.DoesNotMatch(new Regex(@"<a[^>]*\bactive\b[^>]*>\s*Dépenses"), html);
    }

    [Fact]
    public async Task Layout_HomeActive()
    {
        var client = await factory.CreateClientWithProfilesAsync();
        var html = await client.GetStringAsync("/");
        Assert.Matches(new Regex(@"<a[^>]*aria-current=""page""[^>]*>\s*Accueil"), html);
    }

    [Fact]
    public async Task Layout_DepensesActiveOnRecurring()
    {
        var client = await factory.CreateClientWithProfilesAsync();
        var html = await client.GetStringAsync("/Recurring");
        Assert.Matches(new Regex(@"<a[^>]*class=""[^""]*\bdropdown-toggle\b[^""]*\bactive\b[^""]*""[^>]*>\s*Dépenses"), html);
    }

    [Fact]
    public async Task Theme_And_Font_Are_Served()
    {
        var client = await factory.CreateClientWithProfilesAsync();
        var html = await client.GetStringAsync("/");
        Assert.Matches(new Regex(@"href=""/css/theme[^""]*\.css"), html);
        Assert.DoesNotContain("fonts.googleapis", html);

        var css = await client.GetAsync("/css/theme.css");
        Assert.Equal(HttpStatusCode.OK, css.StatusCode);
        var font = await client.GetAsync("/lib/inter/inter-latin-wght-normal.woff2");
        Assert.Equal(HttpStatusCode.OK, font.StatusCode);
    }
}
