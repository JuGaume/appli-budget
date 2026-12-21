using System.Net;
using System.Text.RegularExpressions;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using BudgetFoyer.Web;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

/// <summary>
/// Garde-fous d'accessibilité (complètent un audit axe-core fait dans le navigateur) :
/// chaque champ a un nom, aucune en-tête de tableau n'est vide, les boutons répétés disent sur quoi ils portent.
/// </summary>
public class AccessibilityTests
{
    public static readonly TheoryData<string> Pages = new()
    {
        "/", "/Comptes?account=Common", "/Comptes?account=A", "/Recurring", "/Recurring?account=A", "/Recurring/Edit",
        "/Recurring/Import", "/Exceptional", "/Exceptional?account=A", "/Incomes", "/Incomes/Edit", "/Contributions",
        "/Actuals", "/Forecast", "/Bilan", "/Categories", "/Profils",
    };

    private static async Task<HttpClient> SeededClientAsync(TestWebFactory f)
    {
        var c = await f.CreateClientWithProfilesAsync();
        using var scope = f.Services.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
        await repo.SeedCategoriesAsync();
        var cat = (await repo.GetCategoriesAsync())[0].Id;
        var now = CurrentMonth.Resolve(null);
        await repo.AddAsync(new RecurringExpense { Label = "Loyer", CategoryId = cat, Amount = 900m, Start = now });
        await repo.AddAsync(new RecurringExpense { Label = "Téléphone", CategoryId = cat, Amount = 20m, Start = now, Account = Account.A });
        await repo.AddAsync(new ExceptionalExpense { Label = "Réparation", CategoryId = cat, Amount = 300m, Month = now, Account = Account.A });
        await repo.AddAsync(new Income { Member = Member.A, Label = "Salaire", MonthlyAmount = 2000m, Start = now });
        return c;
    }

    private static readonly Regex Field = new(@"<(input|select|textarea)\b([^>]*)>", RegexOptions.IgnoreCase);

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task Every_field_has_an_accessible_name(string url)
    {
        using var f = new TestWebFactory();
        var html = await (await SeededClientAsync(f)).GetStringAsync(url);

        foreach (Match m in Field.Matches(html))
        {
            var attrs = m.Groups[2].Value;
            if (Regex.IsMatch(attrs, @"type=""(hidden|submit|button)""")) continue;
            if (attrs.Contains("aria-label=\"") || attrs.Contains("aria-labelledby=\"")) continue;
            var id = Regex.Match(attrs, @"\bid=""([^""]+)""").Groups[1].Value;
            Assert.True(id.Length > 0 && html.Contains($"for=\"{id}\""), $"{url} : champ sans nom accessible : {m.Value}");
        }
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task No_table_header_is_empty(string url)
    {
        using var f = new TestWebFactory();
        var html = await (await SeededClientAsync(f)).GetStringAsync(url);
        Assert.DoesNotMatch(new Regex(@"<th\b[^>]*>\s*</th>"), html);
    }

    [Theory]
    [InlineData("/Recurring", "Loyer")]
    [InlineData("/Exceptional?account=A", "Réparation")]
    [InlineData("/Incomes", "Salaire")]
    public async Task Edit_and_delete_buttons_name_the_row_they_act_on(string url, string label)
    {
        using var f = new TestWebFactory();
        var html = WebUtility.HtmlDecode(await (await SeededClientAsync(f)).GetStringAsync(url));
        Assert.Contains($"Modifier<span class=\"visually-hidden\"> « {label} »</span>", html);
        Assert.Contains($"Supprimer<span class=\"visually-hidden\"> « {label} »</span>", html);
    }

    [Fact]
    public async Task Tab_counts_say_what_they_count()
    {
        using var f = new TestWebFactory();
        var html = WebUtility.HtmlDecode(await (await SeededClientAsync(f)).GetStringAsync("/Recurring"));
        Assert.Contains("· 1<span class=\"visually-hidden\"> dépense</span> ·", html);
    }

    [Fact]
    public async Task Skip_link_leads_to_the_main_content()
    {
        using var f = new TestWebFactory();
        var html = await (await f.CreateClientWithProfilesAsync()).GetStringAsync("/");
        var skip = html.IndexOf("href=\"#contenu\"", StringComparison.Ordinal);
        Assert.True(skip >= 0 && skip < html.IndexOf("<nav", StringComparison.Ordinal), "le lien d'évitement doit précéder le menu");
        Assert.Matches(new Regex(@"<main\b[^>]*\bid=""contenu"""), html);
    }
}
