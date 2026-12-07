namespace BudgetFoyer.Core;

public record BudgetData(
    IReadOnlyList<RecurringExpense> Recurring,
    IReadOnlyList<Income> Incomes,
    IReadOnlyList<ExceptionalExpense> Exceptional,
    IReadOnlyList<CategoryActual> Actuals,
    IReadOnlyList<Contribution> Contributions,
    IReadOnlyList<AccountOpening>? Openings = null);

public record CategoryLine(int CategoryId, decimal Planned, decimal Exceptional, decimal? Actual, decimal Total, decimal Personal = 0m);

public record MonthBudget(YearMonth Month, IReadOnlyList<CategoryLine> Lines, decimal TotalExpenses, decimal TotalIncome, decimal CommonExpenses);

public static class BudgetCalculator
{
    public static MonthBudget ForMonth(BudgetData data, YearMonth month)
    {
        var planned = data.Recurring
            .Where(r => r.Account == Account.Common && r.IsActiveIn(month))
            .GroupBy(r => r.CategoryId)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.MonthlyEquivalent));

        var personalHousehold = data.Recurring
            .Where(r => r.Account != Account.Common && r.IsHousehold && r.IsActiveIn(month))
            .Select(r => (r.CategoryId, Amount: r.MonthlyEquivalent))
            .Concat(data.Exceptional
                .Where(e => e.Account != Account.Common && e.IsHousehold && e.Month == month)
                .Select(e => (e.CategoryId, e.Amount)))
            .GroupBy(x => x.CategoryId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        var exceptional = data.Exceptional
            .Where(e => e.Account == Account.Common && e.Month == month)
            .GroupBy(e => e.CategoryId)
            .ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));

        var actuals = data.Actuals
            .Where(a => a.Month == month)
            .GroupBy(a => a.CategoryId)
            .ToDictionary(g => g.Key, g => g.Sum(a => a.Amount));

        var categoryIds = planned.Where(p => p.Value != 0).Select(p => p.Key)
            .Concat(exceptional.Keys)
            .Concat(actuals.Keys)
            .Concat(personalHousehold.Where(p => p.Value != 0).Select(p => p.Key))
            .Distinct()
            .Order();

        var lines = new List<CategoryLine>();
        decimal commonExpenses = 0m;
        foreach (var id in categoryIds)
        {
            var p = planned.GetValueOrDefault(id);
            var e = exceptional.GetValueOrDefault(id);
            decimal? a = actuals.TryGetValue(id, out var av) ? av : null;
            var pers = personalHousehold.GetValueOrDefault(id);
            var common = a ?? (p + e);
            commonExpenses += common;
            lines.Add(new CategoryLine(id, p, e, a, Round(common + pers), pers));
        }

        var totalIncome = data.Incomes.Where(i => i.IsActiveIn(month)).Sum(i => i.MonthlyAmount);
        return new MonthBudget(month, lines, Round(lines.Sum(l => l.Total)), Round(totalIncome), Round(commonExpenses));
    }

    private static decimal Round(decimal x) => Math.Round(x, 2, MidpointRounding.AwayFromZero);
}
