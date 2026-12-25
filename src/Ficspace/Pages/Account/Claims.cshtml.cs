using System.Security.Claims;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Ficspace.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Pages.Account;

public class ClaimsModel(AppDbContext db, IScopeService scopes) : PageModel
{
    public List<SlugClaimRequest> MyRequests { get; set; } = [];
    public string? Message { get; set; }
    public string? ErrorMessage { get; set; }

    [BindProperty] public string RequestedSlug { get; set; } = string.Empty;
    [BindProperty] public SlugTargetType TargetType { get; set; } = SlugTargetType.User;
    [BindProperty] public string? TargetId { get; set; }
    [BindProperty] public string? Comment { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return;
        MyRequests = await db.SlugClaimRequests
            .AsNoTracking()
            .Where(r => r.RequesterId == userId)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Redirect("/account/login");

        var decision = await scopes.ConsumeAsync(userId, Scopes.SlugClaim, ct);
        if (!decision.Allowed)
        {
            ErrorMessage = decision.Reason;
            await OnGetAsync(ct);
            return Page();
        }

        var slug = RequestedSlug.Trim().ToLowerInvariant();
        if (!ReservedSlugs.IsValidFormat(slug))
        {
            ErrorMessage = "Короткий адрес: только латиница, цифры и дефис (3–32 символа).";
            await OnGetAsync(ct);
            return Page();
        }

        if (ReservedSlugs.IsReserved(slug))
        {
            ErrorMessage = "Этот адрес зарезервирован системой.";
            await OnGetAsync(ct);
            return Page();
        }

        if (await db.VanitySlugs.AnyAsync(v => v.Slug == slug, ct))
        {
            ErrorMessage = "Этот короткий адрес уже занят.";
            await OnGetAsync(ct);
            return Page();
        }

        var target = TargetType == SlugTargetType.User
            ? User.Identity?.Name ?? userId
            : (TargetId?.Trim() ?? string.Empty);

        db.SlugClaimRequests.Add(new SlugClaimRequest
        {
            RequesterId = userId,
            TargetType = TargetType,
            TargetId = target,
            RequestedSlug = slug,
            Comment = Comment?.Trim()
        });
        await db.SaveChangesAsync(ct);
        Message = "Заявка отправлена на рассмотрение модераторам.";
        await OnGetAsync(ct);
        return Page();
    }
}
