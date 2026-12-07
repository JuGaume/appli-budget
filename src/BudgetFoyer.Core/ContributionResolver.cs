namespace BudgetFoyer.Core;

public static class ContributionResolver
{
    /// <summary>
    /// Contribution of a member for a month: the stored row if any; otherwise, for a future month,
    /// the latest earlier planned amount (no extra); otherwise zero.
    /// </summary>
    public static (decimal Effective, decimal Extra) Resolve(
        IReadOnlyList<Contribution> all, Member member, YearMonth month, YearMonth current)
    {
        var mine = all.Where(c => c.Member == member).ToList();
        var row = mine.FirstOrDefault(c => c.Month == month);
        if (row is not null) return (row.Effective, row.Extra);
        if (month > current)
        {
            var earlier = mine.Where(c => c.Month < month).OrderByDescending(c => c.Month).FirstOrDefault();
            return (earlier?.Planned ?? 0m, 0m);
        }
        return (0m, 0m);
    }
}
