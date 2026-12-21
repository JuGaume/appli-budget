using System.Net;
using System.Text.RegularExpressions;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using BudgetFoyer.Web;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

public class BilanPageTests
{
    private static async Task<(HttpClient Client, int Courses)> SeedAsync(TestWebFactory f, int year)
    {
        var c = await f.CreateClientWithProfilesAsync();
        using var scope = f.Services.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
        await repo.SeedCategoriesAsync();
        var courses = (await repo.GetCategoriesAsync()).Single(x => x.Name == "Courses").Id;
        await repo.AddAsync(new RecurringExpense { Label = "Courses", CategoryId = courses, Amount = 500m, Start = new(year, 1) });
        await repo.AddAsync(new Income { Member = Member.A, Label = "Salaire", MonthlyAmount = 2000m, Start = new(year, 1) });
        await repo.AddAsync(new CategoryActual { Month = new(year, 1), CategoryId = courses, Amount = 620m });
        await repo.AddAsync(new CategoryActual { Month = new(year, 2), CategoryId = courses, Amount = 450m });
        return (c, courses);
    }

    private static string Plain(string html) =>
        Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " ")), @"\s+", " ");

    [Fact]
    public async Task Past_year_shows_totals_gap_on_entered_months_and_months_to_fill()
    {
        using var f = new TestWebFactory();
        var year = CurrentMonth.Resolve(null).Year - 1;
        var (c, _) = await SeedAsync(f, year);

        var html = await c.GetStringAsync($"/Bilan?year={year}");
        var text = Plain(html);

        Assert.Contains($"De janvier à décembre {year}", text);
        Assert.Contains("Revenus du foyer 24 000,00 €", text);
        Assert.Contains("Dépenses du foyer 6 070,00 €", text);          // 620 + 450 + 10 × 500
        Assert.Contains("Reste sur l'année 17 930,00 €", text);
        Assert.Contains("Total réel saisi pour 2 mois sur 12.", text);
        Assert.Contains("Courses 6 000,00 € 1 070,00 € + 70,00 € 2 / 12 6 070,00 €", text);
        Assert.Contains($"href=\"/Actuals?month={year}-03\"", html);   // mois à compléter
        Assert.Matches(new Regex(@"<a[^>]*aria-current=""page""[^>]*>\s*Bilan"), html);
    }

    [Fact]
    public async Task Current_year_stops_at_the_current_month_and_defaults_to_it()
    {
        using var f = new TestWebFactory();
        var now = CurrentMonth.Resolve(null);
        var (c, _) = await SeedAsync(f, now.Year);

        var text = Plain(await c.GetStringAsync("/Bilan"));

        Assert.Contains(now.Month == 1 ? $"De {Fr.Month(now)}" : $"De janvier à {Fr.Month(now)}", text);
        Assert.Contains($"Total réel saisi pour {Math.Min(2, now.Month)} mois sur {now.Month}.", text);
    }

    [Fact]
    public async Task Future_year_is_labelled_as_a_forecast_without_months_to_fill()
    {
        using var f = new TestWebFactory();
        var year = CurrentMonth.Resolve(null).Year + 1;
        var (c, _) = await SeedAsync(f, year - 1);

        var html = await c.GetStringAsync($"/Bilan?year={year}");

        Assert.Contains($"Prévisionnel de janvier à décembre {year}", Plain(html));
        Assert.DoesNotContain("à saisir", html);
        Assert.DoesNotContain("Total réel saisi pour", html);
    }

    [Fact]
    public async Task Year_navigation_and_invalid_year_fall_back_gracefully()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        var year = CurrentMonth.Resolve(null).Year;

        var html = await c.GetStringAsync("/Bilan?year=abc");
        Assert.Contains($"href=\"/Bilan?year={year - 1}\"", html);
        Assert.Contains($"href=\"/Bilan?year={year + 1}\"", html);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/Bilan?year=99999")).StatusCode);
        Assert.Contains("Aucune dépense sur cette période.", WebUtility.HtmlDecode(html));
    }
}
