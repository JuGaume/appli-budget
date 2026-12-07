using BudgetFoyer.Core;

namespace BudgetFoyer.Tests;

public class SettlementTests
{
    private static readonly YearMonth M = new(2026, 3);

    private static Contribution C(Member m, decimal planned, decimal? actual = null, YearMonth? month = null) =>
        new() { Member = m, Month = month ?? M, Planned = planned, Actual = actual };

    private static readonly YearMonth Now = new(2026, 3);

    private static BudgetData D(Contribution[] c, RecurringExpense[]? r = null, ExceptionalExpense[]? e = null) =>
        new(r ?? [], [], e ?? [], [], c);

    private static Settlement S(params Contribution[] c) => SettlementCalculator.ForMonth(D(c), M, Now);

    [Fact]
    public void A_pays_more_B_owes_half_difference()
    {
        var s = S(C(Member.A, 2000), C(Member.B, 1000));
        Assert.Equal(Member.B, s.From);
        Assert.Equal(Member.A, s.To);
        Assert.Equal(500m, s.Amount);
    }

    [Fact]
    public void B_pays_more_A_owes()
    {
        var s = S(C(Member.A, 1000), C(Member.B, 1500));
        Assert.Equal(Member.A, s.From);
        Assert.Equal(Member.B, s.To);
        Assert.Equal(250m, s.Amount);
    }

    [Fact]
    public void Equal_contributions_give_zero_and_null()
    {
        var s = S(C(Member.A, 1000), C(Member.B, 1000));
        Assert.Null(s.From);
        Assert.Null(s.To);
        Assert.Equal(0m, s.Amount);
    }

    [Fact]
    public void No_contributions_give_zero()
    {
        var s = S();
        Assert.Null(s.From);
        Assert.Null(s.To);
        Assert.Equal(0m, s.Amount);
    }

    [Fact]
    public void Actual_takes_precedence_over_planned()
    {
        var s = S(C(Member.A, 1000, 1400), C(Member.B, 1000));
        Assert.Equal(Member.B, s.From);
        Assert.Equal(200m, s.Amount);
    }

    [Fact]
    public void Other_months_are_ignored()
    {
        var s = S(C(Member.A, 1000), C(Member.B, 1000), C(Member.A, 5000, month: new YearMonth(2026, 4)));
        Assert.Null(s.From);
        Assert.Equal(0m, s.Amount);
    }

    [Fact]
    public void Odd_cent_difference_rounds_away_from_zero()
    {
        var s = S(C(Member.A, 100.01m), C(Member.B, 100.00m));
        Assert.Equal(Member.B, s.From);
        Assert.Equal(Member.A, s.To);
        Assert.Equal(0.01m, s.Amount);
    }

    private static Contribution Ex(Member m, decimal planned, decimal extra) =>
        new() { Member = m, Month = M, Planned = planned, Extra = extra };

    [Fact]
    public void Settlement_ExtraIsExcluded()
    {
        var s = S(Ex(Member.A, 1000, 500), C(Member.B, 1000));
        Assert.Equal(0m, s.Amount);
    }

    [Fact]
    public void Settlement_HouseholdPersonalExpenseReimbursedHalf()
    {
        var e = new ExceptionalExpense { Month = M, Amount = 80m, Account = Account.A, IsHousehold = true };
        var s = SettlementCalculator.ForMonth(D([C(Member.A, 1000), C(Member.B, 1000)], null, [e]), M, Now);
        Assert.Equal(Member.B, s.From);
        Assert.Equal(Member.A, s.To);
        Assert.Equal(40m, s.Amount);
    }

    [Fact]
    public void Settlement_CombinesContributionAndHousehold()
    {
        var r = new RecurringExpense { Amount = 300m, PeriodMonths = 1, Start = M, Account = Account.B, IsHousehold = true };
        var s = SettlementCalculator.ForMonth(D([C(Member.A, 1200), C(Member.B, 1000)], [r]), M, Now);
        Assert.Equal(Member.A, s.From);
        Assert.Equal(Member.B, s.To);
        Assert.Equal(50m, s.Amount);
    }

    [Fact]
    public void Settlement_IgnoresNonHouseholdPersonalExpense()
    {
        var e = new ExceptionalExpense { Month = M, Amount = 80m, Account = Account.A, IsHousehold = false };
        var s = SettlementCalculator.ForMonth(D([C(Member.A, 1000), C(Member.B, 1000)], null, [e]), M, Now);
        Assert.Equal(0m, s.Amount);
    }

    [Fact]
    public void Settlement_QuarterlyHouseholdUsesMonthlyEquivalent()
    {
        var r = new RecurringExpense { Amount = 300m, PeriodMonths = 3, Start = M, Account = Account.B, IsHousehold = true };
        var s = SettlementCalculator.ForMonth(D([C(Member.A, 1000), C(Member.B, 1000)], [r]), M, Now);
        Assert.Equal(Member.A, s.From);
        Assert.Equal(50m, s.Amount);
    }
}
