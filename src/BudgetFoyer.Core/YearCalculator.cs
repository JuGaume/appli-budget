namespace BudgetFoyer.Core;

/// <summary>One category over the year, common account: planned vs actual where an actual was entered.</summary>
/// <param name="PlannedCommon">Recurring + exceptional on the common account, all months of the period.</param>
/// <param name="ActualMonths">Months of the period with an actual entered for this category.</param>
/// <param name="Actual">Sum of the actuals entered (null when none).</param>
/// <param name="Gap">Actual − planned, over the months with an actual only (null when none).</param>
/// <param name="Counted">What the budget counted: actual or planned on the common account, plus personal household spending.</param>
public record YearCategoryLine(int CategoryId, decimal PlannedCommon, int ActualMonths, decimal? Actual, decimal? Gap, decimal Counted);

public record YearMonthLine(YearMonth Month, decimal Income, decimal Expenses, decimal Net, bool HasActuals);

/// <param name="Months">Months covered: the whole year, or January to <c>current</c> for the current year.</param>
/// <param name="IsForecast">The year has not started yet: every figure is planned.</param>
public record YearSummary(
    int Year,
    IReadOnlyList<YearMonthLine> Months,
    IReadOnlyList<YearCategoryLine> Categories,
    decimal Income,
    decimal Expenses,
    bool IsForecast)
{
    public decimal Net => Income - Expenses;
    public int MonthsWithActuals => Months.Count(m => m.HasActuals);
}

public static class YearCalculator
{
    /// <summary>
    /// Sums <see cref="BudgetCalculator.ForMonth"/> over a calendar year, so the figures always match the monthly pages.
    /// For the current year, months after <paramref name="current"/> are left out.
    /// </summary>
    public static YearSummary For(BudgetData data, int year, YearMonth current)
    {
        var last = year == current.Year ? current.Month : 12;
        var budgets = Enumerable.Range(1, last).Select(m => BudgetCalculator.ForMonth(data, new YearMonth(year, m))).ToList();

        var months = budgets.Select(b => new YearMonthLine(
            b.Month, b.TotalIncome, b.TotalExpenses, b.TotalIncome - b.TotalExpenses, b.Lines.Any(l => l.Actual is not null))).ToList();

        var categories = budgets
            .SelectMany(b => b.Lines)
            .GroupBy(l => l.CategoryId)
            .Select(g =>
            {
                var withActual = g.Where(l => l.Actual is not null).ToList();
                decimal? actual = withActual.Count > 0 ? withActual.Sum(l => l.Actual!.Value) : null;
                decimal? gap = actual - withActual.Sum(l => l.Planned + l.Exceptional);
                return new YearCategoryLine(g.Key, g.Sum(l => l.Planned + l.Exceptional), withActual.Count, actual,
                    actual is null ? null : gap, g.Sum(l => l.Total));
            })
            .Where(c => c.Counted != 0 || c.PlannedCommon != 0 || c.Actual is not null)
            .ToList();

        return new YearSummary(year, months, categories,
            months.Sum(m => m.Income), months.Sum(m => m.Expenses), year > current.Year);
    }
}
