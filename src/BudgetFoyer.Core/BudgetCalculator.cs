namespace BudgetFoyer.Core;

public record BudgetData(
    IReadOnlyList<RecurringExpense> Recurring,
    IReadOnlyList<Income> Incomes,
    IReadOnlyList<ExceptionalExpense> Exceptional,
    IReadOnlyList<CategoryActual> Actuals,
    IReadOnlyList<Contribution> Contributions,
    IReadOnlyList<AccountOpening>? Openings = null);

public record CategoryLine(int CategoryId, decimal Planned, decimal Exceptional, decimal? Actual, decimal Total);

public record MonthBudget(YearMonth Month, IReadOnlyList<CategoryLine> Lines, decimal TotalExpenses, decimal TotalIncome);

public static class BudgetCalculator
{
    public static MonthBudget ForMonth(BudgetData data, YearMonth month)
    {
        var planned = data.Recurring
            .Where(r => r.IsActiveIn(month))
            .GroupBy(r => r.CategoryId)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.MonthlyEquivalent));

        var exceptional = data.Exceptional
            .Where(e => e.Month == month)
            .GroupBy(e => e.CategoryId)
            .ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));

        var actuals = data.Actuals
            .Where(a => a.Month == month)
            .GroupBy(a => a.CategoryId)
            .ToDictionary(g => g.Key, g => g.Sum(a => a.Amount));

        var categoryIds = planned.Where(p => p.Value != 0).Select(p => p.Key)
            .Concat(exceptional.Keys)
            .Concat(actuals.Keys)
            .Distinct()
            .Order();

        var lines = new List<CategoryLine>();
        foreach (var id in categoryIds)
        {
            var p = planned.GetValueOrDefault(id);
            var e = exceptional.GetValueOrDefault(id);
            decimal? a = actuals.TryGetValue(id, out var av) ? av : null;
            lines.Add(new CategoryLine(id, p, e, a, Round(a ?? (p + e))));
        }

        var totalIncome = data.Incomes.Where(i => i.IsActiveIn(month)).Sum(i => i.MonthlyAmount);
        return new MonthBudget(month, lines, Round(lines.Sum(l => l.Total)), Round(totalIncome));
    }

    private static decimal Round(decimal x) => Math.Round(x, 2, MidpointRounding.AwayFromZero);
}
