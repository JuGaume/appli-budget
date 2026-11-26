using System.Globalization;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
namespace BudgetFoyer.Web;

/// <summary>Shared helpers for parsing posted form values and formatting them in French.</summary>
public static class MoneyParser
{
    /// <summary>Accepts "12,50", "12.50", "1 234,56" (spaces ignored). More than two decimals is rejected (no silent rounding).</summary>
    public static bool TryParse(string? text, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = new string(text.Where(c => !char.IsWhiteSpace(c)).ToArray()).Replace(',', '.');
        var dot = s.IndexOf('.');
        if (dot >= 0 && s.Length - dot - 1 > 2) return false;
        if (!decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out value)) return false;
        value = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        return true;
    }

    /// <summary>Value for an input field: "12.50" (invariant, works with the parser above).</summary>
    public static string ToField(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}

public static class MonthParser
{
    public static bool TryParse(string? text, out YearMonth month)
    {
        month = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        try { month = YearMonth.Parse(text.Trim()); return true; }
        catch (Exception e) when (e is FormatException or ArgumentOutOfRangeException) { return false; }
    }
}

public static class Fr
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("fr-FR");

    public static string Money(decimal amount) => amount.ToString("C2", Culture);

    public static string PeriodLabel(int months) => months switch
    {
        1 => "Mensuelle",
        3 => "Trimestrielle",
        12 => "Annuelle",
        _ => $"{months} mois",
    };

    public static readonly int[] Periods = [1, 3, 12];
}

/// <summary>Resolves the display names of the two household members (fallback "A"/"B").</summary>
public static class MemberNames
{
    public static async Task<(string A, string B)> LoadAsync(UserManager<ApplicationUser> users)
    {
        var all = await users.Users.AsNoTracking().ToListAsync();
        return (NameFor(all, Member.A), NameFor(all, Member.B));
    }

    private static string NameFor(List<ApplicationUser> all, Member member) =>
        all.FirstOrDefault(u => u.Member == member) is { DisplayName.Length: > 0 } u ? u.DisplayName : member.ToString();
}

public static class CurrentMonth
{
    public static YearMonth Resolve(string? text) =>
        MonthParser.TryParse(text, out var m) ? m : new YearMonth(DateTime.Today.Year, DateTime.Today.Month);
}
