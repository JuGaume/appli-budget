using BudgetFoyer.Core;

namespace BudgetFoyer.Tests;

/// <summary>Bilan de l'année : sommes des mois, écart calculé seulement sur les mois où le réel est saisi.</summary>
public class YearCalculatorTests
{
    private const int Courses = 1, Loyer = 2, Loisirs = 3;

    private static BudgetData Data(IReadOnlyList<CategoryActual>? actuals = null, IReadOnlyList<ExceptionalExpense>? exceptional = null) => new(
        Recurring:
        [
            new RecurringExpense { Label = "Courses", CategoryId = Courses, Amount = 500m, Start = new(2025, 1) },
            new RecurringExpense { Label = "Loyer", CategoryId = Loyer, Amount = 1000m, Start = new(2025, 1) },
            new RecurringExpense { Label = "Sport", CategoryId = Loisirs, Amount = 40m, Start = new(2025, 1), Account = Account.A, IsHousehold = true },
            new RecurringExpense { Label = "Perso", CategoryId = Loisirs, Amount = 99m, Start = new(2025, 1), Account = Account.B },
        ],
        Incomes:
        [
            new Income { Member = Member.A, Label = "Salaire", MonthlyAmount = 2000m, Start = new(2025, 1) },
            new Income { Member = Member.B, Label = "Salaire", MonthlyAmount = 1500m, Start = new(2026, 7) },
        ],
        Exceptional: exceptional ?? [],
        Actuals: actuals ?? [],
        Contributions: []);

    [Fact]
    public void Past_year_covers_twelve_months_and_matches_the_monthly_figures()
    {
        var data = Data();
        var y = YearCalculator.For(data, 2025, current: new(2026, 12));

        Assert.Equal(12, y.Months.Count);
        Assert.False(y.IsForecast);
        Assert.Equal(12 * 2000m, y.Income);
        Assert.Equal(12 * (500m + 1000m + 40m), y.Expenses);   // la dépense perso hors foyer ne compte pas
        Assert.Equal(y.Income - y.Expenses, y.Net);
        for (var m = 1; m <= 12; m++)
            Assert.Equal(BudgetCalculator.ForMonth(data, new(2025, m)).TotalExpenses, y.Months[m - 1].Expenses);
    }

    [Fact]
    public void Current_year_stops_at_the_current_month()
    {
        var y = YearCalculator.For(Data(), 2026, current: new(2026, 9));

        Assert.Equal(9, y.Months.Count);
        Assert.Equal(new YearMonth(2026, 9), y.Months[^1].Month);
        Assert.Equal(9 * 2000m + 3 * 1500m, y.Income);   // le revenu de B commence en juillet
    }

    [Fact]
    public void Future_year_is_a_forecast()
    {
        var y = YearCalculator.For(Data(), 2027, current: new(2026, 12));
        Assert.True(y.IsForecast);
        Assert.Equal(12, y.Months.Count);
    }

    [Fact]
    public void Gap_only_compares_months_where_an_actual_was_entered()
    {
        // Courses : réel saisi en janvier (620) et février (450) seulement.
        var actuals = new List<CategoryActual>
        {
            new() { Month = new(2025, 1), CategoryId = Courses, Amount = 620m },
            new() { Month = new(2025, 2), CategoryId = Courses, Amount = 450m },
        };
        var y = YearCalculator.For(Data(actuals), 2025, current: new(2026, 12));
        var courses = y.Categories.Single(c => c.CategoryId == Courses);

        Assert.Equal(12 * 500m, courses.PlannedCommon);
        Assert.Equal(2, courses.ActualMonths);
        Assert.Equal(1070m, courses.Actual);
        Assert.Equal(1070m - 2 * 500m, courses.Gap);                 // + 70, pas 1070 − 6000
        Assert.Equal(1070m + 10 * 500m, courses.Counted);            // réel quand saisi, prévu sinon
        Assert.Equal(2, y.MonthsWithActuals);
        Assert.True(y.Months[0].HasActuals);
        Assert.False(y.Months[2].HasActuals);
    }

    [Fact]
    public void Category_without_actual_has_no_gap_and_personal_household_spending_is_counted()
    {
        var y = YearCalculator.For(Data(), 2025, current: new(2026, 12));

        var loyer = y.Categories.Single(c => c.CategoryId == Loyer);
        Assert.Null(loyer.Actual);
        Assert.Null(loyer.Gap);
        Assert.Equal(0, loyer.ActualMonths);

        var loisirs = y.Categories.Single(c => c.CategoryId == Loisirs);
        Assert.Equal(0m, loisirs.PlannedCommon);
        Assert.Equal(12 * 40m, loisirs.Counted);
        Assert.Equal(y.Expenses, y.Categories.Sum(c => c.Counted));
    }

    [Fact]
    public void Exceptional_common_spending_is_part_of_the_planned_amount()
    {
        var exc = new List<ExceptionalExpense> { new() { Month = new(2025, 3), Label = "Frigo", CategoryId = Courses, Amount = 700m } };
        var actuals = new List<CategoryActual> { new() { Month = new(2025, 3), CategoryId = Courses, Amount = 1100m } };
        var c = YearCalculator.For(Data(actuals, exc), 2025, current: new(2026, 12)).Categories.Single(x => x.CategoryId == Courses);

        Assert.Equal(12 * 500m + 700m, c.PlannedCommon);
        Assert.Equal(1100m - (500m + 700m), c.Gap);
    }
}
