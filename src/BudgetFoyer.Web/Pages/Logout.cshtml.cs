using BudgetFoyer.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BudgetFoyer.Web.Pages;

public class LogoutModel(SignInManager<ApplicationUser> signInManager) : PageModel
{
    // GET is deliberately not handled: logout is POST only (antiforgery-protected).
    public IActionResult OnGet() => RedirectToPage("/Index");

    public async Task<IActionResult> OnPostAsync()
    {
        await signInManager.SignOutAsync();
        return RedirectToPage("/Login");
    }
}
