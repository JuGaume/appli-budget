namespace BudgetFoyer.Core;

public record Settlement(Member? From, Member? To, decimal Amount);

public static class SettlementCalculator
{
    /// <summary>
    /// d = (effA - effB)/2 + (householdPaidA - householdPaidB)/2; extra deposits are excluded.
    /// d &gt; 0: B owes A; d &lt; 0: A owes B.
    /// </summary>
    public static Settlement ForMonth(BudgetData data, YearMonth month, YearMonth current)
    {
        var effA = ContributionResolver.Resolve(data.Contributions, Member.A, month, current).Effective;
        var effB = ContributionResolver.Resolve(data.Contributions, Member.B, month, current).Effective;
        var foyerA = HouseholdPaidBy(data, Member.A, month);
        var foyerB = HouseholdPaidBy(data, Member.B, month);

        var d = Math.Round((effA - effB) / 2 + (foyerA - foyerB) / 2, 2, MidpointRounding.AwayFromZero);
        if (d == 0m) return new Settlement(null, null, 0m);

        return d > 0
            ? new Settlement(Member.B, Member.A, d)
            : new Settlement(Member.A, Member.B, -d);
    }

    /// <summary>Household expenses paid from a member's personal account (recurring monthly equivalent + exceptional).</summary>
    public static decimal HouseholdPaidBy(BudgetData data, Member member, YearMonth month)
    {
        var account = AccountOf.For(member);
        var recurring = data.Recurring
            .Where(r => r.Account == account && r.IsHousehold && r.IsActiveIn(month))
            .Sum(r => r.MonthlyEquivalent);
        var exceptional = data.Exceptional
            .Where(e => e.Account == account && e.IsHousehold && e.Month == month)
            .Sum(e => e.Amount);
        return Math.Round(recurring + exceptional, 2, MidpointRounding.AwayFromZero);
    }
}
