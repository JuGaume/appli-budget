using BudgetFoyer.Core;
using Microsoft.AspNetCore.Identity;

namespace BudgetFoyer.Data;

public class ApplicationUser : IdentityUser
{
    public string DisplayName { get; set; } = "";
    public Member Member { get; set; }
}
