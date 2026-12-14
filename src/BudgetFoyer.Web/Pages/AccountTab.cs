using BudgetFoyer.Core;

namespace BudgetFoyer.Web.Pages;

/// <summary>One account tab of an expense list: its title, number of items and amount total.</summary>
public record AccountTab(Account Account, string Title, int Count, decimal MonthlyTotal);
