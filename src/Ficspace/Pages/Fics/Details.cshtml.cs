using System.Security.Claims;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Ficspace.Security;
using Ficspace.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Pages.Fics;

public class DetailsModel(AppDbContext db, IScopeService scopes, IContentRenderer renderer) : PageModel
{
    public Fanfic Fic { get; set; } = null!;
    public List<Chapter> VisibleChapters { get; set; } = [];
    public List<Comment> Comments { get; set; } = [];
    public int LikesCount { get; set; }
    public bool IsLiked { get; set; }
    public bool IsOwner { get; set; }
    public string? ErrorMessage { get; set; }

    [BindProperty(SupportsGet = true)] public string? T { get; set; }
    [BindProperty] public string NewComment { get; set; } = string.Empty;
    [BindProperty] public int? ParentCommentId { get; set; }

    public async Task<IActionResult> OnGetAsync(string slug, CancellationToken ct)
    {
        var loaded = await LoadAsync(slug, ct);
        if (loaded is not null) return loaded;

        Fic.ViewsCount++;
        await db.SaveChangesAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostCommentAsync(string slug, CancellationToken ct)
    {
        var loaded = await LoadAsync(slug, ct);
        if (loaded is not null) return loaded;

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return RedirectToPage("/account/login");

        var decision = await scopes.ConsumeAsync(userId, Scopes.CommentCreate, ct);
        if (!decision.Allowed)
        {
            ErrorMessage = decision.Reason;
            return Page();
        }

        if (string.IsNullOrWhiteSpace(NewComment) || NewComment.Length > 5000)
        {
            ErrorMessage = "Комментарий должен быть от 1 до 5000 символов.";
            return Page();
        }

        db.Comments.Add(new Comment
        {
            AuthorId = userId,
            FanficId = Fic.Id,
            ParentCommentId = ParentCommentId,
            Body = NewComment.Trim()
        });
        await db.SaveChangesAsync(ct);
        return Redirect($"/fics/{slug}{(string.IsNullOrEmpty(T) ? "" : $"?t={T}")}");
    }

    public string RenderCommentBody(string body) => renderer.RenderComment(body);

    private async Task<IActionResult?> LoadAsync(string slug, CancellationToken ct)
    {
        var fic = await db.Fanfics
            .Include(f => f.Author)
            .Include(f => f.FanficFandoms).ThenInclude(ff => ff.Fandom)
            .Include(f => f.FanficTags).ThenInclude(ft => ft.Tag)
            .Include(f => f.Chapters)
            .FirstOrDefaultAsync(f => f.Slug == slug, ct);

        if (fic is null) return NotFound();

        var viewerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var isMod = User.IsInRole(Roles.Admin) || User.IsInRole(Roles.Moderator);
        if (!ContentAccessService.CanViewFanfic(fic, viewerId, isMod, T))
            return NotFound();

        Fic = fic;
        IsOwner = viewerId is not null && fic.AuthorId == viewerId;
        VisibleChapters = fic.Chapters
            .Where(c => ContentAccessService.CanViewChapter(fic, c, viewerId, isMod, T, c.ShareToken))
            .OrderBy(c => c.OrderIndex)
            .ToList();

        // Hide unlisted chapters unless owner/mod
        if (!IsOwner && !isMod)
            VisibleChapters = VisibleChapters.Where(c => c.Visibility == Visibility.Public).ToList();

        LikesCount = await db.Bookmarks.CountAsync(b => b.FanficId == fic.Id && b.Kind == BookmarkKind.Like, ct);
        if (viewerId is not null)
            IsLiked = await db.Bookmarks.AnyAsync(b => b.FanficId == fic.Id && b.UserId == viewerId && b.Kind == BookmarkKind.Like, ct);

        Comments = await db.Comments
            .AsNoTracking()
            .Where(c => c.FanficId == fic.Id && c.ParentCommentId == null && !c.IsDeleted)
            .Include(c => c.Author)
            .Include(c => c.Replies.Where(r => !r.IsDeleted)).ThenInclude(r => r.Author)
            .OrderByDescending(c => c.CreatedAt)
            .Take(100)
            .ToListAsync(ct);

        return null;
    }
}
