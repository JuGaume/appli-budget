namespace BudgetFoyer.Core;

public record Settlement(Member? From, Member? To, decimal Amount);

public static class SettlementCalculator
{
    public static Settlement ForMonth(IReadOnlyList<Contribution> contributions, YearMonth month)
    {
        decimal a = 0m, b = 0m;
        foreach (var c in contributions)
        {
            if (c.Month != month) continue;
            if (c.Member == Member.A) a += c.Effective; else b += c.Effective;
        }

        var d = a - b;
        var amount = Math.Round(Math.Abs(d) / 2, 2, MidpointRounding.AwayFromZero);
        if (amount == 0m) return new Settlement(null, null, 0m);

        return d > 0
            ? new Settlement(Member.B, Member.A, amount)
            : new Settlement(Member.A, Member.B, amount);
    }
}
