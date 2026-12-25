using System.Security.Claims;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Ficspace.Security;
using Ficspace.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Pages.Fandoms;

public class DetailsModel(AppDbContext db, IScopeService scopes, IContentRenderer renderer) : PageModel
{
    public Fandom Fandom { get; set; } = null!;
    public List<Fanfic> Fics { get; set; } = [];
    public List<Comment> Threads { get; set; } = [];
    public string? ErrorMessage { get; set; }

    [BindProperty] public string? ThreadTitle { get; set; }
    [BindProperty] public string Body { get; set; } = string.Empty;

    public async Task<IActionResult> OnGetAsync(string slug, CancellationToken ct) =>
        await LoadAsync(slug, ct) ?? Page();

    public async Task<IActionResult> OnPostThreadAsync(string slug, CancellationToken ct)
    {
        var loaded = await LoadAsync(slug, ct);
        if (loaded is not null) return loaded;

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Redirect("/account/login");

        var decision = await scopes.ConsumeAsync(userId, Scopes.ForumCreate, ct);
        if (!decision.Allowed)
        {
            ErrorMessage = decision.Reason;
            return Page();
        }

        if (string.IsNullOrWhiteSpace(Body))
        {
            ErrorMessage = "Введите текст сообщения.";
            return Page();
        }

        db.Comments.Add(new Comment
        {
            AuthorId = userId,
            FandomId = Fandom.Id,
            ThreadTitle = string.IsNullOrWhiteSpace(ThreadTitle) ? null : ThreadTitle.Trim(),
            Body = Body.Trim()
        });
        await db.SaveChangesAsync(ct);
        return Redirect($"/fandoms/{slug}");
    }

    public string RenderBody(string body) => renderer.RenderComment(body);

    private async Task<IActionResult?> LoadAsync(string slug, CancellationToken ct)
    {
        var fandom = await db.Fandoms.AsNoTracking().FirstOrDefaultAsync(f => f.Slug == slug, ct);
        if (fandom is null) return NotFound();

        Fandom = fandom;
        Fics = await db.Fanfics
            .AsNoTracking()
            .Where(f => f.Visibility == Visibility.Public && f.FanficFandoms.Any(ff => ff.FandomId == fandom.Id))
            .Include(f => f.Author)
            .OrderByDescending(f => f.UpdatedAt)
            .Take(40)
            .ToListAsync(ct);

        Threads = await db.Comments
            .AsNoTracking()
            .Where(c => c.FandomId == fandom.Id && c.ParentCommentId == null && !c.IsDeleted)
            .Include(c => c.Author)
            .OrderByDescending(c => c.IsPinned)
            .ThenByDescending(c => c.CreatedAt)
            .Take(50)
            .ToListAsync(ct);

        return null;
    }
}
