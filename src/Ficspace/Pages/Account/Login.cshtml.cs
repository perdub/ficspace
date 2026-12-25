using System.ComponentModel.DataAnnotations;
using Ficspace.Data.Entities;
using Ficspace.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Ficspace.Pages.Account;

public class LoginModel(SignInManager<ApplicationUser> signInManager) : PageModel
{
    [BindProperty, Required] public string Login { get; set; } = string.Empty;
    [BindProperty, Required, DataType(DataType.Password)] public string Password { get; set; } = string.Empty;
    [BindProperty] public bool RememberMe { get; set; } = true;
    public bool HasGoogle { get; set; }
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync()
    {
        var schemes = await signInManager.GetExternalAuthenticationSchemesAsync();
        HasGoogle = schemes.Any(s => s.Name.Equals("Google", StringComparison.OrdinalIgnoreCase));
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
    {
        await OnGetAsync();
        if (!ModelState.IsValid) return Page();

        var user = await signInManager.UserManager.FindByEmailAsync(Login)
                   ?? await signInManager.UserManager.FindByNameAsync(Login);

        if (user is null)
        {
            ErrorMessage = "Неверный логин или пароль.";
            return Page();
        }

        var result = await signInManager.PasswordSignInAsync(user, Password, RememberMe, lockoutOnFailure: true);
        if (result.Succeeded)
            return LocalRedirect(string.IsNullOrEmpty(returnUrl) ? "/" : returnUrl);

        ErrorMessage = result.IsLockedOut ? "Аккаунт временно заблокирован из-за попыток входа." : "Неверный логин или пароль.";
        return Page();
    }
}
