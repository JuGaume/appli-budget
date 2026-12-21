using System.Globalization;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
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

    /// <summary>Value for an input field, in French: "655" or "98,50" (no thousands separator; read back by the parser above).</summary>
    public static string ToField(decimal value) =>
        (value % 1 == 0 ? value.ToString("0", CultureInfo.InvariantCulture) : value.ToString("0.00", CultureInfo.InvariantCulture)).Replace('.', ',');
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

    /// <summary>"décembre 2026".</summary>
    public static string Month(YearMonth month) => new DateTime(month.Year, month.Month, 1).ToString("MMMM yyyy", Culture);

    /// <summary>"décembre".</summary>
    public static string MonthName(YearMonth month) => new DateTime(month.Year, month.Month, 1).ToString("MMMM", Culture);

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
    public static async Task<(string A, string B)> LoadAsync(BudgetRepository repo)
    {
        var all = await repo.GetProfilesAsync();
        return (NameFor(all, Member.A), NameFor(all, Member.B));
    }

    private static string NameFor(IReadOnlyList<Profile> all, Member member) =>
        all.FirstOrDefault(p => p.Member == member) is { DisplayName.Length: > 0 } p ? p.DisplayName : member.ToString();
}

public static class CurrentMonth
{
    public static YearMonth Resolve(string? text) =>
        MonthParser.TryParse(text, out var m) ? m : new YearMonth(DateTime.Today.Year, DateTime.Today.Month);
}

public static class AccountNames
{
    public static string Label(Account a, string nameA, string nameB) => a switch
    {
        Account.A => nameA,
        Account.B => nameB,
        _ => "Commun",
    };

    /// <summary>Parses a posted account; only defined values are accepted (numbers outside 0..2 and unknown names are rejected).</summary>
    public static bool TryParse(string? text, out Account account)
    {
        account = Account.Common;
        return Enum.TryParse(text?.Trim(), ignoreCase: true, out account) && Enum.IsDefined(account);
    }

    public const string UnknownError = "Compte inconnu.";
}

/// <summary>Model of the shared account fields partial.</summary>
public sealed record AccountFields(string Account, bool IsHousehold, string NameA, string NameB);

/// <summary>Message de confirmation affiché une fois, sur la page qui suit un enregistrement.</summary>
public static class Flash
{
    public const string Key = "Flash";

    public static void Set(Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionary tempData, string message) =>
        tempData[Key] = message;
}
