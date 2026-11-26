using System.ComponentModel.DataAnnotations;
using BudgetFoyer.Core;
using BudgetFoyer.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BudgetFoyer.Web.Pages;

public class SetupModel(UserManager<ApplicationUser> userManager) : PageModel
{
    [BindProperty, Required(ErrorMessage = "L'identifiant est obligatoire.")]
    [Display(Name = "Identifiant")]
    public string UserName { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Le nom affiché est obligatoire.")]
    [Display(Name = "Nom affiché")]
    public string DisplayName { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Le mot de passe est obligatoire.")]
    [DataType(DataType.Password)]
    [Display(Name = "Mot de passe")]
    public string Password { get; set; } = "";

    public int ExistingAccounts { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        ExistingAccounts = await userManager.Users.CountAsync();
        return ExistingAccounts >= 2 ? RedirectToPage("/Login") : Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        ExistingAccounts = await userManager.Users.CountAsync();
        if (ExistingAccounts >= 2) return RedirectToPage("/Login");
        if (!ModelState.IsValid) return Page();

        var user = new ApplicationUser
        {
            UserName = UserName.Trim(),
            DisplayName = DisplayName.Trim(),
            Member = ExistingAccounts == 0 ? Member.A : Member.B,
        };
        var result = await userManager.CreateAsync(user, Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, Translate(error));
            return Page();
        }

        return ExistingAccounts + 1 >= 2 ? RedirectToPage("/Login") : RedirectToPage("/Setup");
    }

    private static string Translate(IdentityError error) => error.Code switch
    {
        "PasswordTooShort" => "Le mot de passe doit contenir au moins 10 caractères.",
        "DuplicateUserName" => "Cet identifiant est déjà utilisé.",
        "InvalidUserName" => "L'identifiant contient des caractères non autorisés.",
        _ => "Impossible de créer le compte : " + error.Description,
    };
}
