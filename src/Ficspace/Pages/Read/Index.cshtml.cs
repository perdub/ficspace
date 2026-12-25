using System.Security.Claims;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Ficspace.Security;
using Ficspace.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Pages.Read;

public class IndexModel(AppDbContext db, IScopeService scopes, IContentRenderer renderer) : PageModel
{
    public Fanfic Fic { get; set; } = null!;
    public Chapter Chapter { get; set; } = null!;
    public Chapter? PrevChapter { get; set; }
    public Chapter? NextChapter { get; set; }
    public List<Chapter> NavChapters { get; set; } = [];
    public List<Comment> Comments { get; set; } = [];
    public string? ErrorMessage { get; set; }

    [BindProperty(SupportsGet = true)] public string? T { get; set; }
    [BindProperty(SupportsGet = true)] public string? Ct { get; set; }
    [BindProperty] public string NewComment { get; set; } = string.Empty;

    public async Task<IActionResult> OnGetAsync(string ficSlug, int order, CancellationToken ct) =>
        await LoadAsync(ficSlug, order, ct) ?? Page();

    public async Task<IActionResult> OnPostCommentAsync(string ficSlug, int order, CancellationToken ct)
    {
        var loaded = await LoadAsync(ficSlug, order, ct);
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
            ChapterId = Chapter.Id,
            Body = NewComment.Trim()
        });
        await db.SaveChangesAsync(ct);
        return Redirect($"/read/{ficSlug}/{order}");
    }

    public string RenderCommentBody(string body) => renderer.RenderComment(body);

    private async Task<IActionResult?> LoadAsync(string ficSlug, int order, CancellationToken ct)
    {
        var fic = await db.Fanfics
            .Include(f => f.Author)
            .Include(f => f.Chapters)
            .FirstOrDefaultAsync(f => f.Slug == ficSlug, ct);

        if (fic is null) return NotFound();

        var chapter = fic.Chapters.FirstOrDefault(c => c.OrderIndex == order);
        if (chapter is null) return NotFound();

        var viewerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var isMod = User.IsInRole(Roles.Admin) || User.IsInRole(Roles.Moderator);

        if (!ContentAccessService.CanViewChapter(fic, chapter, viewerId, isMod, T, Ct))
            return NotFound();

        Fic = fic;
        Chapter = chapter;
        var isOwner = viewerId is not null && fic.AuthorId == viewerId;
        NavChapters = fic.Chapters
            .Where(c => isOwner || isMod || c.Visibility == Visibility.Public)
            .OrderBy(c => c.OrderIndex)
            .ToList();

        var idx = NavChapters.FindIndex(c => c.Id == chapter.Id);
        if (idx > 0) PrevChapter = NavChapters[idx - 1];
        if (idx >= 0 && idx < NavChapters.Count - 1) NextChapter = NavChapters[idx + 1];

        Comments = await db.Comments
            .AsNoTracking()
            .Where(c => c.ChapterId == chapter.Id && c.ParentCommentId == null && !c.IsDeleted)
            .Include(c => c.Author)
            .OrderByDescending(c => c.CreatedAt)
            .Take(100)
            .ToListAsync(ct);

        return null;
    }
}
