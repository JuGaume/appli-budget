using BudgetFoyer.Core;

namespace BudgetFoyer.Tests;

public class BudgetCalculatorTests
{
    private static readonly YearMonth May = new(2026, 5);

    private static BudgetData Data(
        IEnumerable<RecurringExpense>? recurring = null,
        IEnumerable<Income>? incomes = null,
        IEnumerable<ExceptionalExpense>? exceptional = null,
        IEnumerable<CategoryActual>? actuals = null)
        => new(
            (recurring ?? []).ToList(),
            (incomes ?? []).ToList(),
            (exceptional ?? []).ToList(),
            (actuals ?? []).ToList(),
            new List<Contribution>());

    private static RecurringExpense Rec(int cat, decimal amount, int period = 1)
        => new() { CategoryId = cat, Amount = amount, PeriodMonths = period, Start = new YearMonth(2026, 1) };

    [Fact]
    public void PlannedPlusExceptional_GivesLineTotal()
    {
        var data = Data(
            recurring: [Rec(1, 300)],
            exceptional: [new ExceptionalExpense { Month = May, CategoryId = 1, Amount = 50 }]);

        var budget = BudgetCalculator.ForMonth(data, May);

        var line = Assert.Single(budget.Lines);
        Assert.Equal(new CategoryLine(1, 300m, 50m, null, 350m), line);
        Assert.Equal(350m, budget.TotalExpenses);
    }

    [Fact]
    public void Actual_ReplacesPlannedPlusExceptional()
    {
        var data = Data(
            recurring: [Rec(1, 300)],
            exceptional: [new ExceptionalExpense { Month = May, CategoryId = 1, Amount = 50 }],
            actuals: [new CategoryActual { Month = May, CategoryId = 1, Amount = 280 }]);

        var budget = BudgetCalculator.ForMonth(data, May);

        var line = Assert.Single(budget.Lines);
        Assert.Equal(280m, line.Total);
        Assert.Equal(280m, line.Actual);
        Assert.Equal(280m, budget.TotalExpenses);
    }

    [Fact]
    public void EmptyMonth_HasNoLinesAndZeroTotals()
    {
        var budget = BudgetCalculator.ForMonth(Data(), May);

        Assert.Empty(budget.Lines);
        Assert.Equal(0m, budget.TotalExpenses);
        Assert.Equal(0m, budget.TotalIncome);
    }

    [Fact]
    public void AnnualRecurring_CountsAsMonthlyEquivalent()
    {
        var budget = BudgetCalculator.ForMonth(Data(recurring: [Rec(2, 1200, 12)]), May);

        Assert.Equal(100m, Assert.Single(budget.Lines).Total);
    }

    [Fact]
    public void IncomeEndedBeforeMonth_IsIgnored()
    {
        var ended = new Income { MonthlyAmount = 2000, Start = new YearMonth(2025, 1), End = new YearMonth(2026, 4) };
        var active = new Income { MonthlyAmount = 1500, Start = new YearMonth(2026, 1) };

        var budget = BudgetCalculator.ForMonth(Data(incomes: [ended, active]), May);

        Assert.Equal(1500m, budget.TotalIncome);
    }

    [Fact]
    public void ZeroActual_StillProducesLine_AndLinesOrderedByCategory()
    {
        var data = Data(
            recurring: [Rec(3, 10)],
            actuals: [new CategoryActual { Month = May, CategoryId = 2, Amount = 0 }]);

        var budget = BudgetCalculator.ForMonth(data, May);

        Assert.Equal([2, 3], budget.Lines.Select(l => l.CategoryId));
        Assert.Equal(0m, budget.Lines[0].Total);
    }
}
