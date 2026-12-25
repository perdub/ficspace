using System.ComponentModel.DataAnnotations;
using Ficspace.Data.Entities;
using Ficspace.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Ficspace.Pages.Account;

public class RegisterModel(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    IPowService pow) : PageModel
{
    [BindProperty, Required, MinLength(3), MaxLength(32)] public string UserName { get; set; } = string.Empty;
    [BindProperty, Required, EmailAddress] public string Email { get; set; } = string.Empty;
    [BindProperty, Required, MinLength(8)] public string Password { get; set; } = string.Empty;
    [BindProperty] public string? DisplayName { get; set; }

    [BindProperty] public string PowSalt { get; set; } = string.Empty;
    [BindProperty] public int PowDifficulty { get; set; }
    [BindProperty] public int PowMemoryKb { get; set; }
    [BindProperty] public int PowIterations { get; set; }
    [BindProperty] public int PowParallelism { get; set; }
    [BindProperty] public long PowExpires { get; set; }
    [BindProperty] public string PowSignature { get; set; } = string.Empty;
    [BindProperty] public string PowNonce { get; set; } = string.Empty;

    public PowChallenge PowTask { get; set; } = null!;
    public string? ErrorMessage { get; set; }

    public void OnGet() => PowTask = pow.CreateChallenge();

    public async Task<IActionResult> OnPostAsync()
    {
        if (!pow.Verify(PowSalt, PowDifficulty, PowMemoryKb, PowIterations, PowParallelism, PowExpires, PowSignature, PowNonce))
        {
            // Step up difficulty on invalid PoW / bad signature
            PowTask = pow.CreateChallenge(RiskLevel.High);
            ErrorMessage = "Не пройдена антибот-проверка (Argon2id PoW). Сложность повышена — попробуйте ещё раз.";
            return Page();
        }

        PowTask = pow.CreateChallenge();

        if (!ModelState.IsValid) return Page();

        var normalizedName = UserName.Trim().ToLowerInvariant();
        if (!ReservedSlugs.IsValidFormat(normalizedName))
        {
            ErrorMessage = "Имя пользователя должно содержать только латиницу, цифры и дефис (3–32 символа).";
            return Page();
        }

        var user = new ApplicationUser
        {
            UserName = normalizedName,
            Email = Email.Trim(),
            DisplayName = string.IsNullOrWhiteSpace(DisplayName) ? normalizedName : DisplayName.Trim()
        };

        var result = await userManager.CreateAsync(user, Password);
        if (!result.Succeeded)
        {
            ErrorMessage = string.Join(" ", result.Errors.Select(e => e.Description));
            return Page();
        }

        await userManager.AddToRoleAsync(user, Roles.User);
        await signInManager.SignInAsync(user, isPersistent: true);
        return Redirect("/");
    }
}
