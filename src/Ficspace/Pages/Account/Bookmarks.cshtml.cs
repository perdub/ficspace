using System.Security.Claims;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Pages.Account;

public class BookmarksModel(AppDbContext db) : PageModel
{
    public List<Bookmark> Items { get; set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return;
        Items = await db.Bookmarks
            .AsNoTracking()
            .Where(b => b.UserId == userId)
            .Include(b => b.Fanfic).ThenInclude(f => f.Author)
            .OrderByDescending(b => b.CreatedAt)
            .ToListAsync(ct);
    }
}
