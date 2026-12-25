using System.Security.Claims;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Pages.Studio;

public class IndexModel(AppDbContext db) : PageModel
{
    public List<Fanfic> MyFics { get; set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return;
        MyFics = await db.Fanfics
            .AsNoTracking()
            .Where(f => f.AuthorId == userId)
            .Include(f => f.Chapters)
            .OrderByDescending(f => f.UpdatedAt)
            .ToListAsync(ct);
    }
}
