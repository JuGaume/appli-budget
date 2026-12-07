using BudgetFoyer.Core;

namespace BudgetFoyer.Web.Charts;

public static class ChartPalette
{
    private static readonly string[] Categories =
        ["#2F5BEA", "#14A39A", "#E8873A", "#7B5CD6", "#6B7A99", "#D65C8F", "#C9A227"];

    public static string ForCategory(IReadOnlyList<Category> allCategories, int categoryId)
    {
        var position = allCategories.OrderBy(c => c.Id).Select(c => c.Id).ToList().IndexOf(categoryId);
        if (position < 0) position = 0;
        return Categories[position % Categories.Length];
    }

    public static string ForAccount(Account account) => account switch
    {
        Account.A => "#E8873A",
        Account.B => "#14A39A",
        _ => "#2F5BEA",
    };
}
