using BudgetFoyer.Core;

namespace BudgetFoyer.Tests;

public class YearMonthTests
{
    [Fact]
    public void AddMonths_December_RollsToJanuary()
        => Assert.Equal(new YearMonth(2027, 1), new YearMonth(2026, 12).AddMonths(1));

    [Fact]
    public void AddMonths_NegativeFromJanuary_RollsToPreviousDecember()
        => Assert.Equal(new YearMonth(2025, 12), new YearMonth(2026, 1).AddMonths(-1));

    [Fact]
    public void AddMonths_Large_Works()
        => Assert.Equal(new YearMonth(2028, 3), new YearMonth(2026, 3).AddMonths(24));

    [Theory]
    [InlineData(0)]
    [InlineData(13)]
    [InlineData(-1)]
    public void Constructor_InvalidMonth_Throws(int month)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new YearMonth(2026, month));

    [Fact]
    public void Parse_Valid()
        => Assert.Equal(new YearMonth(2026, 3), YearMonth.Parse("2026-03"));

    [Fact]
    public void ToString_IsZeroPadded()
        => Assert.Equal("2026-03", new YearMonth(2026, 3).ToString());

    [Theory]
    [InlineData("2026-13")]
    [InlineData("abc")]
    [InlineData("2026")]
    public void Parse_Invalid_Throws(string s)
        => Assert.ThrowsAny<Exception>(() => YearMonth.Parse(s));

    [Fact]
    public void CompareTo_OrdersChronologically()
    {
        var list = new List<YearMonth> { new(2027, 1), new(2026, 12), new(2026, 2) };
        list.Sort();
        Assert.Equal(new[] { new YearMonth(2026, 2), new YearMonth(2026, 12), new YearMonth(2027, 1) }, list);
    }
}

public class DomainModelTests
{
    [Fact]
    public void MonthlyEquivalent_Yearly1200_Is100()
        => Assert.Equal(100m, new RecurringExpense { Amount = 1200m, PeriodMonths = 12 }.MonthlyEquivalent);

    [Fact]
    public void MonthlyEquivalent_RoundsAwayFromZero()
        => Assert.Equal(0.33m, new RecurringExpense { Amount = 1m, PeriodMonths = 3 }.MonthlyEquivalent);

    [Fact]
    public void RecurringExpense_NullEnd_AlwaysActiveAfterStart()
    {
        var e = new RecurringExpense { Start = new YearMonth(2026, 3), End = null };
        Assert.False(e.IsActiveIn(new YearMonth(2026, 2)));
        Assert.True(e.IsActiveIn(new YearMonth(2026, 3)));
        Assert.True(e.IsActiveIn(new YearMonth(2040, 1)));
    }

    [Fact]
    public void RecurringExpense_StartAfterEnd_NeverActive()
    {
        var e = new RecurringExpense { Start = new YearMonth(2026, 6), End = new YearMonth(2026, 3) };
        Assert.False(e.IsActiveIn(new YearMonth(2026, 3)));
        Assert.False(e.IsActiveIn(new YearMonth(2026, 4)));
        Assert.False(e.IsActiveIn(new YearMonth(2026, 6)));
    }

    [Fact]
    public void RecurringExpense_EndInclusive()
    {
        var e = new RecurringExpense { Start = new YearMonth(2026, 1), End = new YearMonth(2026, 3) };
        Assert.True(e.IsActiveIn(new YearMonth(2026, 3)));
        Assert.False(e.IsActiveIn(new YearMonth(2026, 4)));
    }

    [Fact]
    public void Income_Activity()
    {
        var i = new Income { Start = new YearMonth(2026, 1), End = new YearMonth(2026, 3) };
        Assert.True(i.IsActiveIn(new YearMonth(2026, 2)));
        Assert.False(i.IsActiveIn(new YearMonth(2025, 12)));
        Assert.False(i.IsActiveIn(new YearMonth(2026, 4)));
        Assert.True(new Income { Start = new YearMonth(2026, 1) }.IsActiveIn(new YearMonth(2050, 1)));
    }

    [Fact]
    public void Contribution_Effective_UsesActualElsePlanned()
    {
        Assert.Equal(50m, new Contribution { Planned = 50m }.Effective);
        Assert.Equal(40m, new Contribution { Planned = 50m, Actual = 40m }.Effective);
        Assert.Equal(0m, new Contribution { Planned = 50m, Actual = 0m }.Effective);
    }

    [Fact]
    public void Member_Values() { Assert.Equal(0, (int)Member.A); Assert.Equal(1, (int)Member.B); }
}
