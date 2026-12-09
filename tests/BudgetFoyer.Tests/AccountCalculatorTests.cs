using BudgetFoyer.Core;

namespace BudgetFoyer.Tests;

public class AccountCalculatorTests
{
    private static readonly YearMonth M = new(2026, 3);
    private static readonly YearMonth Now = M;

    private static BudgetData D(
        RecurringExpense[]? r = null, Income[]? i = null, ExceptionalExpense[]? e = null,
        Contribution[]? c = null, AccountOpening[]? o = null, CategoryActual[]? a = null) =>
        new(r ?? [], i ?? [], e ?? [], a ?? [], c ?? [], o);

    private static Contribution C(Member m, decimal planned, YearMonth? month = null, decimal extra = 0m) =>
        new() { Member = m, Month = month ?? M, Planned = planned, Extra = extra };

    private static Income I(Member m, decimal amount, YearMonth? start = null, string label = "Salaire") =>
        new() { Member = m, MonthlyAmount = amount, Start = start ?? M, Label = label };

    private static decimal Sum(IReadOnlyList<AccountLine> lines) => lines.Sum(l => l.Amount);

    [Fact]
    public void Common_InIsContributionsPlusExtra_OutIsCommonExpenses()
    {
        var data = D(
            r: [new RecurringExpense { Label = "Loyer", CategoryId = 1, Amount = 1500, Start = M }],
            c: [C(Member.A, 1000, extra: 200), C(Member.B, 800)]);

        var m = AccountCalculator.ForMonth(data, Account.Common, M, Now)!;

        Assert.Equal(0m, m.Opening);
        Assert.Equal(2000m, Sum(m.In));
        Assert.Contains(m.In, l => l.Kind == LineKind.Contribution && l.Member == Member.A && l.Amount == 1000m);
        Assert.Contains(m.In, l => l.Kind == LineKind.Extra && l.Member == Member.A && l.Amount == 200m);
        Assert.Contains(m.In, l => l.Kind == LineKind.Contribution && l.Member == Member.B && l.Amount == 800m);
        Assert.DoesNotContain(m.In, l => l.Kind == LineKind.Extra && l.Member == Member.B);
        var outLine = Assert.Single(m.Out);
        Assert.Equal(LineKind.CommonExpenses, outLine.Kind);
        Assert.Equal(1500m, outLine.Amount);
        Assert.Equal(500m, m.Closing);
    }

    [Fact]
    public void Personal_LinesAndReimbursement()
    {
        var data = D(
            i: [I(Member.A, 3000), I(Member.B, 2500)],
            c: [C(Member.A, 1000), C(Member.B, 800)],
            e: [new ExceptionalExpense { Month = M, Label = "Courses", CategoryId = 1, Amount = 100, Account = Account.A, IsHousehold = true }]);

        var a = AccountCalculator.ForMonth(data, Account.A, M, Now)!;
        Assert.Contains(a.In, l => l.Kind == LineKind.Income && l.Amount == 3000m && l.Label == "Salaire");
        Assert.Contains(a.In, l => l.Kind == LineKind.ReimbursementReceived && l.Amount == 150m);
        Assert.Contains(a.Out, l => l.Kind == LineKind.Contribution && l.Amount == 1000m && l.Member == Member.A);
        Assert.Contains(a.Out, l => l.Kind == LineKind.Expense && l.Amount == 100m && l.Label == "Courses");
        Assert.DoesNotContain(a.Out, l => l.Kind == LineKind.ReimbursementPaid);
        Assert.Equal(2050m, a.Closing);

        var b = AccountCalculator.ForMonth(data, Account.B, M, Now)!;
        Assert.Equal(2500m, Sum(b.In));
        Assert.DoesNotContain(b.In, l => l.Kind == LineKind.ReimbursementReceived);
        Assert.Contains(b.Out, l => l.Kind == LineKind.Contribution && l.Amount == 800m);
        Assert.Contains(b.Out, l => l.Kind == LineKind.ReimbursementPaid && l.Amount == 150m);
        Assert.DoesNotContain(b.Out, l => l.Kind == LineKind.Expense);
        Assert.Equal(1550m, b.Closing);
    }

    [Fact]
    public void Personal_NonHouseholdExpenseLowersOnlyOwnBalance()
    {
        var data = D(
            i: [I(Member.A, 3000), I(Member.B, 2500)],
            e: [new ExceptionalExpense { Month = M, Label = "Livre", CategoryId = 1, Amount = 70, Account = Account.A, IsHousehold = false }]);

        var a = AccountCalculator.ForMonth(data, Account.A, M, Now)!;
        var expense = Assert.Single(a.Out);
        Assert.Equal(LineKind.Expense, expense.Kind);
        Assert.Equal(70m, expense.Amount);
        Assert.DoesNotContain(a.In, l => l.Kind == LineKind.ReimbursementReceived);
        Assert.Equal(2930m, a.Closing);

        var b = AccountCalculator.ForMonth(data, Account.B, M, Now)!;
        Assert.Empty(b.Out);
        Assert.Equal(2500m, b.Closing);
    }

    [Fact]
    public void Chain_CarriesClosingToNextMonth()
    {
        var data = D(
            i: [I(Member.A, 3000)],
            r: [new RecurringExpense { Label = "Sport", CategoryId = 1, Amount = 120, PeriodMonths = 3, Start = M, Account = Account.A }],
            c: [C(Member.A, 1000), C(Member.B, 1000), C(Member.A, 1100, M.AddMonths(1)), C(Member.B, 1100, M.AddMonths(1))]);

        var m1 = AccountCalculator.ForMonth(data, Account.A, M, Now)!;
        var m2 = AccountCalculator.ForMonth(data, Account.A, M.AddMonths(1), Now)!;

        Assert.Equal(1960m, m1.Closing); // 3000 - 1000 - 40
        Assert.Equal(m1.Closing, m2.Opening);
        Assert.Equal(1960m + 3000m - 1100m - 40m, m2.Closing);
    }

    [Fact]
    public void Opening_StartsChainAtItsMonthAndBalance()
    {
        var data = D(
            i: [I(Member.A, 3000, new YearMonth(2026, 1))],
            o: [new AccountOpening { Account = Account.A, Month = new YearMonth(2026, 6), Balance = 500 }]);

        Assert.Equal(new YearMonth(2026, 6), AccountCalculator.StartOf(data, Account.A, Now));
        Assert.Null(AccountCalculator.ForMonth(data, Account.A, new YearMonth(2026, 5), Now));
        var june = AccountCalculator.ForMonth(data, Account.A, new YearMonth(2026, 6), Now)!;
        Assert.Equal(500m, june.Opening);
        Assert.Equal(3500m, june.Closing);
        Assert.Equal(3500m, AccountCalculator.ForMonth(data, Account.A, new YearMonth(2026, 7), Now)!.Opening);
    }

    [Fact]
    public void Opening_NegativeBalanceAllowed()
    {
        var data = D(o: [new AccountOpening { Account = Account.Common, Month = M, Balance = -250.5m }]);

        var m = AccountCalculator.ForMonth(data, Account.Common, M, Now)!;
        Assert.Equal(-250.5m, m.Opening);
        Assert.Equal(-250.5m, m.Closing);
    }

    [Fact]
    public void NoOpening_StartsAtFirstMovementFromZero()
    {
        var data = D(i: [I(Member.A, 3000, new YearMonth(2026, 3))]);

        Assert.Equal(new YearMonth(2026, 3), AccountCalculator.StartOf(data, Account.A, Now));
        Assert.Null(AccountCalculator.ForMonth(data, Account.A, new YearMonth(2026, 2), Now));
        var m = AccountCalculator.ForMonth(data, Account.A, new YearMonth(2026, 3), Now)!;
        Assert.Equal(0m, m.Opening);
        Assert.Equal(3000m, m.Closing);
        Assert.Null(AccountCalculator.StartOf(data, Account.B, Now));
        Assert.Null(AccountCalculator.StartOf(data, Account.Common, Now));
    }

    [Fact]
    public void NoData_StartOfIsNull()
    {
        var data = D();

        foreach (var acc in new[] { Account.Common, Account.A, Account.B })
        {
            Assert.Null(AccountCalculator.StartOf(data, acc, Now));
            Assert.Null(AccountCalculator.ForMonth(data, acc, Now, Now));
        }
    }

    [Fact]
    public void FutureMonth_UsesResolverFallback()
    {
        var data = D(c: [C(Member.A, 900, new YearMonth(2026, 12))]);

        var m = AccountCalculator.ForMonth(data, Account.Common, new YearMonth(2027, 2), Now)!;
        Assert.Contains(m.In, l => l.Kind == LineKind.Contribution && l.Member == Member.A && l.Amount == 900m);
        Assert.Equal(900m * 3, m.Closing);
    }

    [Fact]
    public void Start_UsesEarliestMovementPerAccount()
    {
        var data = D(
            r: [new RecurringExpense { Label = "Loyer", CategoryId = 1, Amount = 800, Start = new YearMonth(2026, 4) }],
            e: [new ExceptionalExpense { Month = new YearMonth(2026, 2), Label = "X", CategoryId = 1, Amount = 10, Account = Account.B }],
            a: [new CategoryActual { Month = new YearMonth(2026, 3), CategoryId = 1, Amount = 50 }],
            c: [C(Member.A, 100, new YearMonth(2026, 5))]);

        var early = new YearMonth(2026, 1);
        Assert.Equal(new YearMonth(2026, 3), AccountCalculator.StartOf(data, Account.Common, early));
        Assert.Equal(new YearMonth(2026, 5), AccountCalculator.StartOf(data, Account.A, early));
        Assert.Equal(new YearMonth(2026, 2), AccountCalculator.StartOf(data, Account.B, early));
    }

    [Fact]
    public void NoOpening_PastMovementsStartAtCurrentMonthFromZero()
    {
        var data = D(
            r: [new RecurringExpense { Label = "Loyer", CategoryId = 1, Amount = 800, Start = new YearMonth(2020, 7) }],
            c: [C(Member.A, 1000, new YearMonth(2020, 7)), C(Member.A, 1000, new YearMonth(2026, 12))]);
        var current = new YearMonth(2026, 12);

        Assert.Equal(current, AccountCalculator.StartOf(data, Account.Common, current));
        Assert.Null(AccountCalculator.ForMonth(data, Account.Common, current.AddMonths(-1), current));
        var m = AccountCalculator.ForMonth(data, Account.Common, current, current)!;
        Assert.Equal(0m, m.Opening);
        Assert.Equal(1000m - 800m, m.Closing);
    }

    [Fact]
    public void Opening_InPastStillStartsAtItsMonth()
    {
        var data = D(
            c: [C(Member.A, 1000, new YearMonth(2020, 7))],
            o: [new AccountOpening { Account = Account.Common, Month = new YearMonth(2026, 1), Balance = 100 }]);

        Assert.Equal(new YearMonth(2026, 1), AccountCalculator.StartOf(data, Account.Common, new YearMonth(2026, 12)));
    }
}
