using System.Globalization;

namespace BudgetFoyer.Core;

public readonly record struct YearMonth : IComparable<YearMonth>
{
    public int Year { get; }
    public int Month { get; }

    public YearMonth(int year, int month)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(month, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(month, 12);
        Year = year;
        Month = month;
    }

    public YearMonth AddMonths(int n)
    {
        var index = Year * 12 + (Month - 1) + n;
        var year = (int)Math.Floor(index / 12.0);
        return new YearMonth(year, index - year * 12 + 1);
    }

    public int CompareTo(YearMonth other)
    {
        var c = Year.CompareTo(other.Year);
        return c != 0 ? c : Month.CompareTo(other.Month);
    }

    public static bool operator <(YearMonth a, YearMonth b) => a.CompareTo(b) < 0;
    public static bool operator >(YearMonth a, YearMonth b) => a.CompareTo(b) > 0;
    public static bool operator <=(YearMonth a, YearMonth b) => a.CompareTo(b) <= 0;
    public static bool operator >=(YearMonth a, YearMonth b) => a.CompareTo(b) >= 0;

    public override string ToString() => $"{Year:D4}-{Month:D2}";

    public static YearMonth Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var parts = s.Split('-');
        if (parts.Length != 2
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var y)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var m))
            throw new FormatException($"Invalid YearMonth: '{s}'. Expected yyyy-MM.");
        return new YearMonth(y, m);
    }
}
