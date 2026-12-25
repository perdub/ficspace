using Ficspace.Data;
using Ficspace.Data.Entities;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

using Microsoft.AspNetCore.OutputCaching;

namespace Ficspace.Pages;

[OutputCache(PolicyName = "public-pages")]
public class IndexModel(AppDbContext db) : PageModel
{
    public List<Fanfic> LatestFics { get; set; } = [];
    public List<Fandom> Fandoms { get; set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        LatestFics = await db.Fanfics
            .AsNoTracking()
            .Where(f => f.Visibility == Visibility.Public)
            .Include(f => f.Author)
            .Include(f => f.FanficFandoms).ThenInclude(ff => ff.Fandom)
            .Include(f => f.FanficTags).ThenInclude(ft => ft.Tag)
            .OrderByDescending(f => f.UpdatedAt)
            .Take(12)
            .ToListAsync(ct);

        Fandoms = await db.Fandoms
            .AsNoTracking()
            .OrderBy(f => f.Name)
            .Take(12)
            .ToListAsync(ct);
    }
}
