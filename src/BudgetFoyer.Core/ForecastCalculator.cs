namespace BudgetFoyer.Core;

public record ForecastRow(YearMonth Month, decimal Income, decimal Expenses, decimal Net, decimal Cumulative);

public static class ForecastCalculator
{
    public static IReadOnlyList<ForecastRow> Next12(BudgetData data, YearMonth from)
    {
        var rows = new List<ForecastRow>(12);
        var cumulative = 0m;
        for (var i = 0; i < 12; i++)
        {
            var month = from.AddMonths(i);
            var budget = BudgetCalculator.ForMonth(data, month);
            var net = Round(budget.TotalIncome - budget.TotalExpenses);
            cumulative = Round(cumulative + net);
            rows.Add(new ForecastRow(month, budget.TotalIncome, budget.TotalExpenses, net, cumulative));
        }
        return rows;
    }

    private static decimal Round(decimal x) => Math.Round(x, 2, MidpointRounding.AwayFromZero);
}
