using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetFoyer.Tests;

public class FixWaveTests
{
    [Fact]
    public async Task Configured_urls_override_is_honoured_because_appsettings_sets_none()
    {
        const string url = "http://127.0.0.1:5999";
        var previous = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
        Environment.SetEnvironmentVariable("ASPNETCORE_URLS", url);
        try
        {
            using var f = new TestWebFactory();
            await f.CreateClientWithProfilesAsync();
            var config = f.Services.GetRequiredService<IConfiguration>();
            Assert.Equal(url, config["urls"]);    // env var resolves to the host "urls" setting
        }
        finally { Environment.SetEnvironmentVariable("ASPNETCORE_URLS", previous); }
    }

    [Fact]
    public void Service_unit_declares_listen_address_and_no_appsettings_urls()
    {
        var root = FindRepoRoot();
        Assert.Contains("Environment=ASPNETCORE_URLS=http://127.0.0.1:5080",
            File.ReadAllText(Path.Combine(root, "deploy", "budget-foyer.service")));
        Assert.DoesNotContain("\"Urls\"",
            File.ReadAllText(Path.Combine(root, "src", "BudgetFoyer.Web", "appsettings.json")));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "deploy", "budget-foyer.service")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Racine du dépôt introuvable.");
    }

    [Fact]
    public async Task Incomes_list_and_edit_show_display_names_not_raw_A_B()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<BudgetRepository>().AddAsync(new Income
            { Member = Member.A, Label = "Salaire", MonthlyAmount = 2000m, Start = new YearMonth(2026, 1) });

        var list = await (await c.GetAsync("/Incomes")).Content.ReadAsStringAsync();
        Assert.Matches("class=\"nav-link active\"[^>]*>Alice ", list);
        Assert.DoesNotContain(">A <", list);

        var edit = await (await c.GetAsync("/Incomes/Edit")).Content.ReadAsStringAsync();
        Assert.Matches(@"<option[^>]*value=""0""[^>]*>Alice</option>", edit);
        Assert.Matches(@"<option[^>]*value=""1""[^>]*>Bob</option>", edit);
    }

    [Fact]
    public async Task Contributions_prefill_planned_from_latest_earlier_month_without_saving()
    {
        using var f = new TestWebFactory();
        var c = await f.CreateClientWithProfilesAsync();
        using (var scope = f.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<BudgetRepository>();
            await repo.AddAsync(new Contribution { Member = Member.A, Month = new YearMonth(2026, 9), Planned = 111m });
            await repo.AddAsync(new Contribution { Member = Member.A, Month = new YearMonth(2026, 10), Planned = 1200m, Actual = 1000m });
            await repo.AddAsync(new Contribution { Member = Member.B, Month = new YearMonth(2026, 10), Planned = 800m });
            await repo.AddAsync(new Contribution { Member = Member.A, Month = new YearMonth(2026, 12), Planned = 999m });
        }
        var html = await (await c.GetAsync("/Contributions?month=2026-11")).Content.ReadAsStringAsync();
        Assert.Matches(@"name=""PlannedA""[^>]*value=""1200""|value=""1200""[^>]*name=""PlannedA""", html);
        Assert.Matches(@"name=""PlannedB""[^>]*value=""800""|value=""800""[^>]*name=""PlannedB""", html);
        Assert.Matches(@"name=""ActualA""[^>]*value=""""|value=""""[^>]*name=""ActualA""", html);

        using var scope2 = f.Services.CreateScope();
        var all = (await scope2.ServiceProvider.GetRequiredService<BudgetRepository>().LoadAsync()).Contributions;
        Assert.DoesNotContain(all, x => x.Month == new YearMonth(2026, 11));
    }
}
