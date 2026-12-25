using Ficspace.Data;
using Ficspace.Data.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

using Microsoft.AspNetCore.OutputCaching;

namespace Ficspace.Pages.Fics;

[OutputCache(PolicyName = "public-pages")]
public class IndexModel(AppDbContext db) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public string? Fandom { get; set; }
    [BindProperty(SupportsGet = true)] public string? Tag { get; set; }
    [BindProperty(SupportsGet = true)] public ContentRating? Rating { get; set; }
    [BindProperty(SupportsGet = true)] public FanficStatus? Status { get; set; }
    [BindProperty(SupportsGet = true)] public string Sort { get; set; } = "updated";
    [BindProperty(SupportsGet = true)] public int PageNum { get; set; } = 1;

    public List<Fanfic> Items { get; set; } = [];
    public List<Fandom> AllFandoms { get; set; } = [];
    public List<Tag> AllTags { get; set; } = [];
    public int TotalCount { get; set; }
    public int PageSize => 12;

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (PageNum < 1) PageNum = 1;

        AllFandoms = await db.Fandoms.AsNoTracking().OrderBy(f => f.Name).ToListAsync(ct);
        AllTags = await db.Tags.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct);

        var query = db.Fanfics
            .AsNoTracking()
            .Where(f => f.Visibility == Visibility.Public);

        if (!string.IsNullOrWhiteSpace(Q))
        {
            var term = Q.Trim().ToLowerInvariant();
            query = query.Where(f =>
                f.Title.ToLower().Contains(term) ||
                (f.Summary != null && f.Summary.ToLower().Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(Fandom))
            query = query.Where(f => f.FanficFandoms.Any(ff => ff.Fandom.Slug == Fandom));

        if (!string.IsNullOrWhiteSpace(Tag))
            query = query.Where(f => f.FanficTags.Any(ft => ft.Tag.Slug == Tag));

        if (Rating.HasValue)
            query = query.Where(f => f.Rating == Rating.Value);

        if (Status.HasValue)
            query = query.Where(f => f.Status == Status.Value);

        query = Sort switch
        {
            "views" => query.OrderByDescending(f => f.ViewsCount),
            "new" => query.OrderByDescending(f => f.CreatedAt),
            _ => query.OrderByDescending(f => f.UpdatedAt)
        };

        TotalCount = await query.CountAsync(ct);
        Items = await query
            .Include(f => f.Author)
            .Include(f => f.FanficFandoms).ThenInclude(ff => ff.Fandom)
            .Include(f => f.FanficTags).ThenInclude(ft => ft.Tag)
            .Skip((PageNum - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(ct);
    }
}
