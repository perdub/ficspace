using System.Security.Claims;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Ficspace.Security;
using Ficspace.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Pages.Studio.Fics;

public class NewModel(AppDbContext db, IScopeService scopes) : PageModel
{
    [BindProperty] public string Title { get; set; } = string.Empty;
    [BindProperty] public string? Summary { get; set; }
    [BindProperty] public ContentRating Rating { get; set; } = ContentRating.All;
    [BindProperty] public Visibility Visibility { get; set; } = Visibility.Private;
    [BindProperty] public List<int> FandomIds { get; set; } = [];
    [BindProperty] public List<int> TagIds { get; set; } = [];

    public List<Fandom> AllFandoms { get; set; } = [];
    public List<Tag> AllTags { get; set; } = [];
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        AllFandoms = await db.Fandoms.AsNoTracking().OrderBy(f => f.Name).ToListAsync(ct);
        AllTags = await db.Tags.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Redirect("/account/login");

        var decision = await scopes.ConsumeAsync(userId, Scopes.FicCreate, ct);
        if (!decision.Allowed)
        {
            ErrorMessage = decision.Reason;
            await OnGetAsync(ct);
            return Page();
        }

        if (string.IsNullOrWhiteSpace(Title) || Title.Length > 200)
        {
            ErrorMessage = "Укажите название (до 200 символов).";
            await OnGetAsync(ct);
            return Page();
        }

        var slug = SlugService.Slugify(Title);
        if (await db.Fanfics.AnyAsync(f => f.Slug == slug, ct))
            slug = $"{slug}-{Guid.NewGuid().ToString("N")[..5]}";

        var fic = new Fanfic
        {
            Title = Title.Trim(),
            Slug = slug,
            Summary = Summary?.Trim(),
            AuthorId = userId,
            Rating = Rating,
            Visibility = Visibility,
            Status = FanficStatus.InProgress,
            ShareToken = Visibility == Visibility.Unlisted ? ContentAccessService.GenerateShareToken() : null
        };

        foreach (var fid in FandomIds.Distinct())
            fic.FanficFandoms.Add(new FanficFandom { FandomId = fid });
        foreach (var tid in TagIds.Distinct())
            fic.FanficTags.Add(new FanficTag { TagId = tid });

        db.Fanfics.Add(fic);
        await db.SaveChangesAsync(ct);
        return Redirect($"/studio/fics/{fic.Id}");
    }
}
