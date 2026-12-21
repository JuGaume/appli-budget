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
    public async Task Layout_ComptesWithoutQuery_HighlightsCommonItem()
    {
        var client = await factory.CreateClientWithProfilesAsync();
        var html = await client.GetStringAsync("/Comptes");
        Assert.Matches(new Regex(@"<a[^>]*dropdown-item active[^>]*aria-current=""page""[^>]*>\s*Compte commun"), html);
        Assert.DoesNotMatch(new Regex(@"<a[^>]*dropdown-toggle[^>]*aria-current"), html);
    }

    [Fact]
    public async Task Layout_ComptesLowercaseAccount_HighlightsItemWithAriaCurrent()
    {
        var client = await factory.CreateClientWithProfilesAsync();
        var html = await client.GetStringAsync("/Comptes?account=a");
        Assert.Matches(new Regex(@"<a[^>]*dropdown-item active[^>]*aria-current=""page""[^>]*>\s*Compte de Alice"), html);
        Assert.DoesNotMatch(new Regex(@"<a[^>]*dropdown-item active[^>]*>\s*Compte commun"), html);
        Assert.DoesNotMatch(new Regex(@"<a[^>]*dropdown-toggle[^>]*aria-current"), html);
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

    [Theory]
    [InlineData("/Comptes?account=Common")]
    [InlineData("/Recurring")]
    [InlineData("/Exceptional")]
    [InlineData("/Incomes")]
    [InlineData("/Contributions")]
    [InlineData("/Actuals")]
    [InlineData("/Profils")]
    [InlineData("/Forecast")]
    [InlineData("/")]
    public async Task AllPages_UseThemeCards(string url)
    {
        var client = await factory.CreateClientWithProfilesAsync();
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("bf-card", html);
        Assert.Contains("bf-page-title", html);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/Contributions")]
    [InlineData("/Actuals")]
    [InlineData("/Forecast")]
    [InlineData("/Categories")]
    public async Task EveryTable_ScrollsInsideItsCard_OnPhones(string url)
    {
        var client = await factory.CreateClientWithProfilesAsync();
        var html = await client.GetStringAsync(url);
        var tables = Regex.Matches(html, "<table");
        Assert.NotEmpty(tables);
        foreach (Match t in tables)
        {
            var before = html[..t.Index];
            var opened = before.LastIndexOf("table-responsive", StringComparison.Ordinal);
            Assert.True(opened >= 0 && !before[opened..].Contains("</table>"), $"Tableau hors de .table-responsive sur {url}");
        }
    }
}
