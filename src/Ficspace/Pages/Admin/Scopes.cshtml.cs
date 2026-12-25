using System.Security.Claims;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Ficspace.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Pages.Admin;

[Authorize(Policy = "RequireAdmin")]
public class ScopesModel(AppDbContext db) : PageModel
{
    public List<UserPermissionOverride> Overrides { get; set; } = [];
    public string? Message { get; set; }
    public string? ErrorMessage { get; set; }

    [BindProperty] public string TargetUserName { get; set; } = string.Empty;
    [BindProperty] public string ScopeKey { get; set; } = Scopes.CommentCreate;
    [BindProperty] public PermissionEffect Effect { get; set; } = PermissionEffect.Deny;
    [BindProperty] public int? CustomDailyLimit { get; set; }
    [BindProperty] public string? Reason { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Overrides = await db.UserPermissionOverrides
            .AsNoTracking()
            .Include(o => o.User)
            .OrderByDescending(o => o.CreatedAt)
            .Take(50)
            .ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostAddAsync(CancellationToken ct)
    {
        var target = await db.Users.FirstOrDefaultAsync(u => u.UserName == TargetUserName.Trim().ToLowerInvariant(), ct);
        if (target is null)
        {
            ErrorMessage = "Пользователь не найден.";
            await OnGetAsync(ct);
            return Page();
        }

        db.UserPermissionOverrides.Add(new UserPermissionOverride
        {
            UserId = target.Id,
            ScopeKey = ScopeKey,
            Effect = Effect,
            CustomDailyLimit = CustomDailyLimit,
            Reason = Reason?.Trim(),
            GrantedById = User.FindFirstValue(ClaimTypes.NameIdentifier)
        });
        await db.SaveChangesAsync(ct);
        Message = "Ограничение/разрешение применено.";
        await OnGetAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken ct)
    {
        var ov = await db.UserPermissionOverrides.FindAsync([id], ct);
        if (ov is not null)
        {
            db.UserPermissionOverrides.Remove(ov);
            await db.SaveChangesAsync(ct);
        }
        return Redirect("/admin/scopes");
    }
}
