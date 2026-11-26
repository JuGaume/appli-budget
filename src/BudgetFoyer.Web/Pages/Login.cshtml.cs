using System.ComponentModel.DataAnnotations;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BudgetFoyer.Web.Pages;

public class LoginModel(
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> userManager) : PageModel
{
    [BindProperty, Required, Display(Name = "Identifiant")]
    public string UserName { get; set; } = "";

    [BindProperty, Required, DataType(DataType.Password), Display(Name = "Mot de passe")]
    public string Password { get; set; } = "";

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync() =>
        await userManager.Users.AnyAsync() ? Page() : RedirectToPage("/Setup");

    public async Task<IActionResult> OnPostAsync()
    {
        if (!await userManager.Users.AnyAsync()) return RedirectToPage("/Setup");

        if (ModelState.IsValid)
        {
            var user = await userManager.FindByNameAsync(UserName.Trim());
            if (user is not null)
            {
                var result = await signInManager.PasswordSignInAsync(
                    user, Password, isPersistent: true, lockoutOnFailure: true);
                if (result.Succeeded)
                    return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "/");
            }
            else
            {
                // Same work as a real failed attempt, to limit timing differences.
                await Task.Run(() => userManager.PasswordHasher.HashPassword(new ApplicationUser(), Password));
            }
        }

        // Single generic message: never reveal whether the account exists or is locked.
        Error = "Identifiant ou mot de passe incorrect.";
        return Page();
    }
}
