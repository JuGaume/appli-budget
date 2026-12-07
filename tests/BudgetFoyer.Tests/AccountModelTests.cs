using BudgetFoyer.Core;

namespace BudgetFoyer.Tests;

public class AccountModelTests
{
    private static readonly YearMonth Current = new(2026, 12);

    private static Contribution Row(YearMonth m, decimal planned, decimal? actual = null, decimal extra = 0) =>
        new() { Member = Member.A, Month = m, Planned = planned, Actual = actual, Extra = extra };

    [Fact]
    public void CountsForHousehold_TrueForCommonWhateverStored() =>
        Assert.True(new RecurringExpense { Account = Account.Common, IsHousehold = false }.CountsForHousehold);

    [Fact]
    public void CountsForHousehold_FollowsFlagForPersonal() =>
        Assert.False(new ExceptionalExpense { Account = Account.A, IsHousehold = false }.CountsForHousehold);

    [Fact]
    public void AccountOf_MapsMembers()
    {
        Assert.Equal(Account.A, AccountOf.For(Member.A));
        Assert.Equal(Account.B, AccountOf.For(Member.B));
    }

    [Fact]
    public void Resolver_ExistingRow_ReturnsEffectiveAndExtra() =>
        Assert.Equal((450m, 100m),
            ContributionResolver.Resolve([Row(Current, 500, 450, 100)], Member.A, Current, Current));

    [Fact]
    public void Resolver_MissingPastOrCurrentMonth_ReturnsZero() =>
        Assert.Equal((0m, 0m),
            ContributionResolver.Resolve([Row(new(2026, 10), 500)], Member.A, Current, Current));

    [Fact]
    public void Resolver_MissingFutureMonth_ReusesLatestEarlierPlanned() =>
        Assert.Equal((600m, 0m),
            ContributionResolver.Resolve(
                [Row(new(2026, 10), 500), Row(new(2026, 11), 600, 650, 50)], Member.A, new(2027, 3), Current));

    [Fact]
    public void Resolver_MissingFutureMonth_NoEarlierRow_ReturnsZero() =>
        Assert.Equal((0m, 0m),
            ContributionResolver.Resolve([], Member.A, new(2027, 3), Current));
}
