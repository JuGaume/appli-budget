using BudgetFoyer.Core;

namespace BudgetFoyer.Tests;

public class SettlementTests
{
    private static readonly YearMonth M = new(2026, 3);

    private static Contribution C(Member m, decimal planned, decimal? actual = null, YearMonth? month = null) =>
        new() { Member = m, Month = month ?? M, Planned = planned, Actual = actual };

    [Fact]
    public void A_pays_more_B_owes_half_difference()
    {
        var s = SettlementCalculator.ForMonth([C(Member.A, 2000), C(Member.B, 1000)], M);
        Assert.Equal(Member.B, s.From);
        Assert.Equal(Member.A, s.To);
        Assert.Equal(500m, s.Amount);
    }

    [Fact]
    public void B_pays_more_A_owes()
    {
        var s = SettlementCalculator.ForMonth([C(Member.A, 1000), C(Member.B, 1500)], M);
        Assert.Equal(Member.A, s.From);
        Assert.Equal(Member.B, s.To);
        Assert.Equal(250m, s.Amount);
    }

    [Fact]
    public void Equal_contributions_give_zero_and_null()
    {
        var s = SettlementCalculator.ForMonth([C(Member.A, 1000), C(Member.B, 1000)], M);
        Assert.Null(s.From);
        Assert.Null(s.To);
        Assert.Equal(0m, s.Amount);
    }

    [Fact]
    public void No_contributions_give_zero()
    {
        var s = SettlementCalculator.ForMonth([], M);
        Assert.Null(s.From);
        Assert.Null(s.To);
        Assert.Equal(0m, s.Amount);
    }

    [Fact]
    public void Actual_takes_precedence_over_planned()
    {
        var s = SettlementCalculator.ForMonth([C(Member.A, 1000, 1400), C(Member.B, 1000)], M);
        Assert.Equal(Member.B, s.From);
        Assert.Equal(200m, s.Amount);
    }

    [Fact]
    public void Other_months_are_ignored()
    {
        var s = SettlementCalculator.ForMonth(
            [C(Member.A, 1000), C(Member.B, 1000), C(Member.A, 5000, month: new YearMonth(2026, 4))], M);
        Assert.Null(s.From);
        Assert.Equal(0m, s.Amount);
    }

    [Fact]
    public void Odd_cent_difference_rounds_away_from_zero()
    {
        var s = SettlementCalculator.ForMonth([C(Member.A, 100.01m), C(Member.B, 100.00m)], M);
        Assert.Equal(Member.B, s.From);
        Assert.Equal(Member.A, s.To);
        Assert.Equal(0.01m, s.Amount);
    }
}
