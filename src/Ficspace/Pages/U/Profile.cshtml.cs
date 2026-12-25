using System.Security.Claims;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Ficspace.Security;
using Ficspace.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Pages.U;

public class ProfileModel(AppDbContext db, IScopeService scopes, IContentRenderer renderer) : PageModel
{
    public ApplicationUser ProfileUser { get; set; } = null!;
    public List<Fanfic> Fics { get; set; } = [];
    public List<Comment> WallComments { get; set; } = [];
    public string? ErrorMessage { get; set; }

    [BindProperty] public string Body { get; set; } = string.Empty;

    public async Task<IActionResult> OnGetAsync(string username, CancellationToken ct) =>
        await LoadAsync(username, ct) ?? Page();

    public async Task<IActionResult> OnPostWallAsync(string username, CancellationToken ct)
    {
        var loaded = await LoadAsync(username, ct);
        if (loaded is not null) return loaded;

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Redirect("/account/login");

        var decision = await scopes.ConsumeAsync(userId, Scopes.CommentCreate, ct);
        if (!decision.Allowed)
        {
            ErrorMessage = decision.Reason;
            return Page();
        }

        if (string.IsNullOrWhiteSpace(Body) || Body.Length > 3000)
        {
            ErrorMessage = "Сообщение должно быть от 1 до 3000 символов.";
            return Page();
        }

        db.Comments.Add(new Comment
        {
            AuthorId = userId,
            ProfileUserId = ProfileUser.Id,
            Body = Body.Trim()
        });
        await db.SaveChangesAsync(ct);
        return Redirect($"/u/{username}");
    }

    public string RenderBody(string body) => renderer.RenderComment(body);

    private async Task<IActionResult?> LoadAsync(string username, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.UserName == username.ToLowerInvariant(), ct);
        if (user is null) return NotFound();

        ProfileUser = user;
        var viewerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var isOwner = viewerId == user.Id;

        Fics = await db.Fanfics
            .AsNoTracking()
            .Where(f => f.AuthorId == user.Id && (isOwner || f.Visibility == Visibility.Public))
            .OrderByDescending(f => f.UpdatedAt)
            .ToListAsync(ct);

        WallComments = await db.Comments
            .AsNoTracking()
            .Where(c => c.ProfileUserId == user.Id && c.ParentCommentId == null && !c.IsDeleted)
            .Include(c => c.Author)
            .OrderByDescending(c => c.CreatedAt)
            .Take(50)
            .ToListAsync(ct);

        return null;
    }
}
