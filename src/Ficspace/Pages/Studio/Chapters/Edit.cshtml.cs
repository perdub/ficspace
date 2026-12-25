using System.Security.Claims;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Ficspace.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Pages.Studio.Chapters;

public class EditModel(AppDbContext db, IContentRenderer renderer, IUserQuotaService quota) : PageModel
{
    public Chapter Chapter { get; set; } = null!;
    public Fanfic Fic { get; set; } = null!;
    public List<Chapter> SiblingChapters { get; set; } = [];
    public string? Message { get; set; }
    public string? ErrorMessage { get; set; }

    [BindProperty] public string Title { get; set; } = string.Empty;
    [BindProperty] public string ContentRaw { get; set; } = string.Empty;
    [BindProperty] public string? AuthorNoteBefore { get; set; }
    [BindProperty] public string? AuthorNoteAfter { get; set; }
    [BindProperty] public Visibility Visibility { get; set; }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct) =>
        await LoadAsync(id, ct) ?? Page();

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, ct);
        if (loaded is not null) return loaded;

        // Block embedding foreign /media/{guid} belonging to another user or fanfic
        var disallowed = await quota.FindDisallowedMediaRefsAsync(ContentRaw ?? string.Empty, Fic, ct);
        if (disallowed.Count > 0)
        {
            ErrorMessage = $"Нельзя переиспользовать чужие медиафайлы ({disallowed.Count} шт.). Загрузите их в этот фанфик — расход идёт с квоты владельца.";
            return Page();
        }

        var lookup = SiblingChapters.ToDictionary(c => c.Id, c => c.OrderIndex);
        Chapter.Title = string.IsNullOrWhiteSpace(Title) ? Chapter.Title : Title.Trim();
        Chapter.ContentRaw = ContentRaw ?? string.Empty;
        Chapter.ContentHtml = renderer.Render(Chapter.ContentRaw, cid =>
            lookup.TryGetValue(cid, out var ord) ? $"/read/{Fic.Slug}/{ord}" : null);
        Chapter.WordCount = renderer.CountWords(Chapter.ContentHtml);
        Chapter.AuthorNoteBefore = AuthorNoteBefore?.Trim();
        Chapter.AuthorNoteAfter = AuthorNoteAfter?.Trim();
        Chapter.Visibility = Visibility;
        if (Visibility == Visibility.Unlisted && string.IsNullOrEmpty(Chapter.ShareToken))
            Chapter.ShareToken = ContentAccessService.GenerateShareToken();
        Chapter.UpdatedAt = DateTimeOffset.UtcNow;
        Fic.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        Message = $"Сохранено ({Chapter.WordCount} слов).";
        return Page();
    }

    private async Task<IActionResult?> LoadAsync(int id, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var ch = await db.Chapters
            .Include(c => c.Fanfic).ThenInclude(f => f.Chapters)
            .Include(c => c.Fanfic).ThenInclude(f => f.CoAuthors)
            .FirstOrDefaultAsync(c => c.Id == id, ct);

        if (ch is null || userId is null)
            return NotFound();

        var isAllowed = ch.Fanfic.AuthorId == userId
                        || User.IsInRole("Admin")
                        || ch.Fanfic.CoAuthors.Any(c => c.UserId == userId && c.CanEditChapters);
        if (!isAllowed)
            return NotFound();

        Chapter = ch;
        Fic = ch.Fanfic;
        SiblingChapters = Fic.Chapters.OrderBy(c => c.OrderIndex).ToList();
        Title = ch.Title;
        ContentRaw = ch.ContentRaw;
        AuthorNoteBefore = ch.AuthorNoteBefore;
        AuthorNoteAfter = ch.AuthorNoteAfter;
        Visibility = ch.Visibility;
        return null;
    }
}
