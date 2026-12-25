using System.Security.Claims;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Ficspace.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Pages.Studio.Fics;

public class ManageModel(AppDbContext db, IUserQuotaService quota) : PageModel
{
    public Fanfic Fic { get; set; } = null!;
    public List<Chapter> Chapters { get; set; } = [];
    public List<FanficCoAuthor> CoAuthors { get; set; } = [];
    public QuotaStatus OwnerQuota { get; set; } = null!;
    public string? Message { get; set; }
    public string? ErrorMessage { get; set; }

    [BindProperty] public string Title { get; set; } = string.Empty;
    [BindProperty] public string? Summary { get; set; }
    [BindProperty] public FanficStatus Status { get; set; }
    [BindProperty] public ContentRating Rating { get; set; }
    [BindProperty] public Visibility Visibility { get; set; }
    [BindProperty] public string? NewChapterTitle { get; set; }
    [BindProperty] public string? ChapterOrderCsv { get; set; }
    [BindProperty] public string? CoAuthorUserName { get; set; }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct) =>
        await LoadAsync(id, ct) ?? Page();

    public async Task<IActionResult> OnPostAddCoAuthorAsync(int id, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, ct);
        if (loaded is not null) return loaded;

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Fic.AuthorId != userId && !User.IsInRole("Admin"))
        {
            ErrorMessage = "Только владелец может добавлять соавторов.";
            return Page();
        }

        var normalized = CoAuthorUserName?.Trim().ToLowerInvariant();
        var target = await db.Users.FirstOrDefaultAsync(u => u.UserName == normalized, ct);
        if (target is null || target.Id == Fic.AuthorId)
        {
            ErrorMessage = "Пользователь не найден или уже является владельцем.";
            return Page();
        }

        if (!await db.FanficCoAuthors.AnyAsync(c => c.FanficId == Fic.Id && c.UserId == target.Id, ct))
        {
            db.FanficCoAuthors.Add(new FanficCoAuthor { FanficId = Fic.Id, UserId = target.Id });
            await db.SaveChangesAsync(ct);
        }
        return Redirect($"/studio/fics/{id}");
    }

    public async Task<IActionResult> OnPostRemoveCoAuthorAsync(int id, string coAuthorId, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, ct);
        if (loaded is not null) return loaded;

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Fic.AuthorId != userId && !User.IsInRole("Admin"))
            return Forbid();

        var entry = await db.FanficCoAuthors.FirstOrDefaultAsync(c => c.FanficId == Fic.Id && c.UserId == coAuthorId, ct);
        if (entry is not null)
        {
            db.FanficCoAuthors.Remove(entry);
            await db.SaveChangesAsync(ct);
        }
        return Redirect($"/studio/fics/{id}");
    }

    public async Task<IActionResult> OnPostSaveInfoAsync(int id, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, ct);
        if (loaded is not null) return loaded;

        Fic.Title = string.IsNullOrWhiteSpace(Title) ? Fic.Title : Title.Trim();
        Fic.Summary = Summary?.Trim();
        Fic.Status = Status;
        Fic.Rating = Rating;
        Fic.Visibility = Visibility;
        if (Visibility == Visibility.Unlisted && string.IsNullOrEmpty(Fic.ShareToken))
            Fic.ShareToken = ContentAccessService.GenerateShareToken();
        Fic.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        Message = "Настройки фанфика сохранены.";
        return Page();
    }

    public async Task<IActionResult> OnPostAddChapterAsync(int id, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, ct);
        if (loaded is not null) return loaded;

        var nextOrder = Chapters.Count == 0 ? 1 : Chapters.Max(c => c.OrderIndex) + 1;
        var chapter = new Chapter
        {
            FanficId = Fic.Id,
            OrderIndex = nextOrder,
            Title = string.IsNullOrWhiteSpace(NewChapterTitle) ? $"Глава {nextOrder}" : NewChapterTitle.Trim(),
            Visibility = Visibility.Private
        };
        db.Chapters.Add(chapter);
        Fic.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Redirect($"/studio/chapters/{chapter.Id}/edit");
    }

    public async Task<IActionResult> OnPostReorderAsync(int id, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, ct);
        if (loaded is not null) return loaded;

        if (!string.IsNullOrWhiteSpace(ChapterOrderCsv))
        {
            var ids = ChapterOrderCsv.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => int.TryParse(s, out var v) ? v : -1)
                .Where(v => v > 0)
                .ToList();

            var order = 1;
            foreach (var cid in ids)
            {
                var ch = Chapters.FirstOrDefault(c => c.Id == cid);
                if (ch is not null) ch.OrderIndex = order++;
            }
            await db.SaveChangesAsync(ct);
            Message = "Порядок глав обновлён.";
        }
        return Redirect($"/studio/fics/{id}");
    }

    private async Task<IActionResult?> LoadAsync(int id, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var fic = await db.Fanfics
            .Include(f => f.Chapters)
            .Include(f => f.CoAuthors).ThenInclude(c => c.User)
            .FirstOrDefaultAsync(f => f.Id == id, ct);

        if (fic is null || userId is null)
            return NotFound();

        var isCoAuthor = fic.CoAuthors.Any(c => c.UserId == userId);
        if (fic.AuthorId != userId && !isCoAuthor && !User.IsInRole("Admin"))
            return NotFound();

        Fic = fic;
        Chapters = fic.Chapters.OrderBy(c => c.OrderIndex).ToList();
        CoAuthors = fic.CoAuthors.OrderBy(c => c.AddedAt).ToList();
        OwnerQuota = await quota.GetQuotaAsync(fic.AuthorId, ct);
        Title = fic.Title;
        Summary = fic.Summary;
        Status = fic.Status;
        Rating = fic.Rating;
        Visibility = fic.Visibility;
        return null;
    }
}
