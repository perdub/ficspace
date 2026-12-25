using Ficspace.Data;
using Ficspace.Data.Entities;
using Ficspace.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Pages;

public class VanityModel(AppDbContext db) : PageModel
{
    public async Task<IActionResult> OnGetAsync(string slug, CancellationToken ct)
    {
        var normalized = slug.Trim().ToLowerInvariant();
        if (ReservedSlugs.IsReserved(normalized))
            return NotFound();

        var entry = await db.VanitySlugs
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Slug == normalized, ct);

        if (entry is null)
            return NotFound();

        return entry.TargetType switch
        {
            SlugTargetType.User => Redirect($"/u/{entry.TargetId}"),
            SlugTargetType.Fanfic => Redirect($"/fics/{entry.TargetId}"),
            SlugTargetType.Fandom => Redirect($"/fandoms/{entry.TargetId}"),
            _ => NotFound()
        };
    }
}
