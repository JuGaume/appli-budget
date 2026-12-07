namespace BudgetFoyer.Core;

public enum Member { A = 0, B = 1 }

public enum Account { Common = 0, A = 1, B = 2 }

public static class AccountOf
{
    public static Account For(Member m) => m == Member.A ? Account.A : Account.B;
}

public class AccountOpening
{
    public int Id { get; set; }
    public Account Account { get; set; }
    public YearMonth Month { get; set; }
    public decimal Balance { get; set; }
}

public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

public class RecurringExpense
{
    public int Id { get; set; }
    public string Label { get; set; } = "";
    public int CategoryId { get; set; }
    public decimal Amount { get; set; }
    public int PeriodMonths { get; set; } = 1;
    public YearMonth Start { get; set; }
    public YearMonth? End { get; set; }
    public Account Account { get; set; } = Account.Common;
    public bool IsHousehold { get; set; }

    public bool CountsForHousehold => Account == Account.Common || IsHousehold;

    public decimal MonthlyEquivalent => Math.Round(Amount / PeriodMonths, 2, MidpointRounding.AwayFromZero);

    public bool IsActiveIn(YearMonth m) => m >= Start && (End is null || m <= End.Value);
}

public class Income
{
    public int Id { get; set; }
    public Member Member { get; set; }
    public string Label { get; set; } = "";
    public decimal MonthlyAmount { get; set; }
    public YearMonth Start { get; set; }
    public YearMonth? End { get; set; }

    public bool IsActiveIn(YearMonth m) => m >= Start && (End is null || m <= End.Value);
}

public class Contribution
{
    public int Id { get; set; }
    public Member Member { get; set; }
    public YearMonth Month { get; set; }
    public decimal Planned { get; set; }
    public decimal? Actual { get; set; }
    public decimal Extra { get; set; }

    public decimal Effective => Actual ?? Planned;
}

public class ExceptionalExpense
{
    public int Id { get; set; }
    public YearMonth Month { get; set; }
    public string Label { get; set; } = "";
    public int CategoryId { get; set; }
    public decimal Amount { get; set; }
    public Account Account { get; set; } = Account.Common;
    public bool IsHousehold { get; set; }

    public bool CountsForHousehold => Account == Account.Common || IsHousehold;
}

public class CategoryActual
{
    public int Id { get; set; }
    public YearMonth Month { get; set; }
    public int CategoryId { get; set; }
    public decimal Amount { get; set; }
}

/// <summary>A local household profile (no password): one per <see cref="Member"/>.</summary>
public class Profile
{
    public int Id { get; set; }
    public Member Member { get; set; }
    public string DisplayName { get; set; } = "";
}
