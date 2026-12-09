namespace BudgetFoyer.Core;

public enum LineKind { Income, Contribution, Extra, Expense, CommonExpenses, ReimbursementReceived, ReimbursementPaid }

public record AccountLine(LineKind Kind, decimal Amount, Member? Member = null, string? Label = null);

public record AccountMonth(Account Account, YearMonth Month, decimal Opening,
    IReadOnlyList<AccountLine> In, IReadOnlyList<AccountLine> Out, decimal Closing);

public static class AccountCalculator
{
    /// <summary>
    /// First month of an account's balance chain: its opening month if any; otherwise the current month,
    /// or the first later month with a movement on the account; null when the account has no movement.
    /// Without an opening balance, past months are not reconstructed: the balance starts at 0 today.
    /// </summary>
    public static YearMonth? StartOf(BudgetData data, Account account, YearMonth current)
    {
        var opening = OpeningOf(data, account);
        if (opening is not null) return opening.Month;

        IEnumerable<YearMonth> months;
        if (account == Account.Common)
        {
            months = data.Contributions.Select(c => c.Month)
                .Concat(data.Recurring.Where(r => r.Account == Account.Common).Select(r => r.Start))
                .Concat(data.Exceptional.Where(e => e.Account == Account.Common).Select(e => e.Month))
                .Concat(data.Actuals.Select(a => a.Month));
        }
        else
        {
            var member = MemberOf(account);
            months = data.Incomes.Where(i => i.Member == member).Select(i => i.Start)
                .Concat(data.Contributions.Where(c => c.Member == member).Select(c => c.Month))
                .Concat(data.Recurring.Where(r => r.Account == account).Select(r => r.Start))
                .Concat(data.Exceptional.Where(e => e.Account == account).Select(e => e.Month));
        }

        var list = months.ToList();
        if (list.Count == 0) return null;
        var earliest = list.Min();
        return earliest < current ? current : earliest;
    }

    /// <summary>True when the account has an explicit opening balance.</summary>
    public static bool HasOpening(BudgetData data, Account account) => OpeningOf(data, account) is not null;

    /// <summary>Lines and balances of an account for a month; null before the account's start month.</summary>
    public static AccountMonth? ForMonth(BudgetData data, Account account, YearMonth month, YearMonth current)
    {
        var start = StartOf(data, account, current);
        if (start is null || month < start.Value) return null;

        var balance = OpeningOf(data, account)?.Balance ?? 0m;
        AccountMonth? result = null;
        for (var m = start.Value; m <= month; m = m.AddMonths(1))
        {
            var (inLines, outLines) = Lines(data, account, m, current);
            var closing = Round(balance + inLines.Sum(l => l.Amount) - outLines.Sum(l => l.Amount));
            result = new AccountMonth(account, m, balance, inLines, outLines, closing);
            balance = closing;
        }
        return result;
    }

    private static (List<AccountLine> In, List<AccountLine> Out) Lines(
        BudgetData data, Account account, YearMonth month, YearMonth current)
    {
        var inLines = new List<AccountLine>();
        var outLines = new List<AccountLine>();

        if (account == Account.Common)
        {
            foreach (var member in new[] { Member.A, Member.B })
                AddContribution(inLines, data, member, month, current);
            var common = BudgetCalculator.ForMonth(data, month).CommonExpenses;
            if (common != 0m) outLines.Add(new AccountLine(LineKind.CommonExpenses, common));
            return (inLines, outLines);
        }

        var me = MemberOf(account);
        foreach (var income in data.Incomes.Where(i => i.Member == me && i.IsActiveIn(month)))
            inLines.Add(new AccountLine(LineKind.Income, income.MonthlyAmount, me, income.Label));

        AddContribution(outLines, data, me, month, current);
        foreach (var r in data.Recurring.Where(r => r.Account == account && r.IsActiveIn(month)))
            outLines.Add(new AccountLine(LineKind.Expense, r.MonthlyEquivalent, me, r.Label));
        foreach (var e in data.Exceptional.Where(e => e.Account == account && e.Month == month))
            outLines.Add(new AccountLine(LineKind.Expense, e.Amount, me, e.Label));

        var settlement = SettlementCalculator.ForMonth(data, month, current);
        if (settlement.Amount != 0m)
        {
            if (settlement.To == me) inLines.Add(new AccountLine(LineKind.ReimbursementReceived, settlement.Amount, settlement.From));
            if (settlement.From == me) outLines.Add(new AccountLine(LineKind.ReimbursementPaid, settlement.Amount, settlement.To));
        }
        return (inLines, outLines);
    }

    private static void AddContribution(List<AccountLine> lines, BudgetData data, Member member, YearMonth month, YearMonth current)
    {
        var (effective, extra) = ContributionResolver.Resolve(data.Contributions, member, month, current);
        if (effective != 0m) lines.Add(new AccountLine(LineKind.Contribution, effective, member));
        if (extra != 0m) lines.Add(new AccountLine(LineKind.Extra, extra, member));
    }

    private static AccountOpening? OpeningOf(BudgetData data, Account account) =>
        (data.Openings ?? []).Where(o => o.Account == account).OrderByDescending(o => o.Month).FirstOrDefault();

    private static Member MemberOf(Account account) => account switch
    {
        Account.A => Member.A,
        Account.B => Member.B,
        _ => throw new ArgumentOutOfRangeException(nameof(account), account, "Not a personal account."),
    };

    private static decimal Round(decimal x) => Math.Round(x, 2, MidpointRounding.AwayFromZero);
}
