using System.Security.Claims;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Ficspace.Security;
using Ficspace.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Pages.Fandoms;

public class IndexModel(AppDbContext db, IScopeService scopes) : PageModel
{
    public List<Fandom> Items { get; set; } = [];
    public string? Message { get; set; }
    public string? ErrorMessage { get; set; }

    [BindProperty] public string Name { get; set; } = string.Empty;
    [BindProperty] public string Category { get; set; } = "Другое";
    [BindProperty] public string? Description { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Items = await db.Fandoms.AsNoTracking().OrderBy(f => f.Name).ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostCreateAsync(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Redirect("/account/login");

        var decision = await scopes.ConsumeAsync(userId, Scopes.FandomCreate, ct);
        if (!decision.Allowed)
        {
            ErrorMessage = decision.Reason;
            await OnGetAsync(ct);
            return Page();
        }

        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 120)
        {
            ErrorMessage = "Укажите название фандома (до 120 символов).";
            await OnGetAsync(ct);
            return Page();
        }

        var slug = SlugService.Slugify(Name);
        if (await db.Fandoms.AnyAsync(f => f.Slug == slug, ct))
            slug = $"{slug}-{Guid.NewGuid().ToString("N")[..4]}";

        db.Fandoms.Add(new Fandom
        {
            Name = Name.Trim(),
            Slug = slug,
            Category = string.IsNullOrWhiteSpace(Category) ? "Другое" : Category.Trim(),
            Description = Description?.Trim(),
            CreatedById = userId
        });
        await db.SaveChangesAsync(ct);
        Message = "Фандом создан.";
        return Redirect($"/fandoms/{slug}");
    }
}
