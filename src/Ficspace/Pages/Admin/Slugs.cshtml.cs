using System.Security.Claims;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Ficspace.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Pages.Admin;

public class SlugsModel(AppDbContext db) : PageModel
{
    public List<SlugClaimRequest> Requests { get; set; } = [];
    public string? Message { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Requests = await db.SlugClaimRequests
            .AsNoTracking()
            .Include(r => r.Requester)
            .OrderBy(r => r.Status)
            .ThenByDescending(r => r.CreatedAt)
            .ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostApproveAsync(int id, CancellationToken ct)
    {
        var req = await db.SlugClaimRequests.FindAsync([id], ct);
        if (req is null || req.Status != ClaimStatus.Pending) return Redirect("/admin/slugs");

        if (ReservedSlugs.IsReserved(req.RequestedSlug) || await db.VanitySlugs.AnyAsync(v => v.Slug == req.RequestedSlug, ct))
        {
            req.Status = ClaimStatus.Rejected;
            req.ReviewNote = "Адрес занят или зарезервирован.";
        }
        else
        {
            db.VanitySlugs.Add(new VanitySlug
            {
                Slug = req.RequestedSlug,
                TargetType = req.TargetType,
                TargetId = req.TargetId
            });
            req.Status = ClaimStatus.Approved;
        }

        req.ReviewedById = User.FindFirstValue(ClaimTypes.NameIdentifier);
        req.ReviewedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Redirect("/admin/slugs");
    }

    public async Task<IActionResult> OnPostRejectAsync(int id, CancellationToken ct)
    {
        var req = await db.SlugClaimRequests.FindAsync([id], ct);
        if (req is null) return Redirect("/admin/slugs");

        req.Status = ClaimStatus.Rejected;
        req.ReviewedById = User.FindFirstValue(ClaimTypes.NameIdentifier);
        req.ReviewedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Redirect("/admin/slugs");
    }
}
