using System.Security.Claims;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Ficspace.Security;
using Ficspace.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Pages.Admin;

[Authorize(Policy = "RequireAdmin")]
public class SecurityModel(AppDbContext db, ISecuritySettingsService settingsService, IAppSettingsService appSettings) : PageModel
{
    public int UsersCount { get; set; }
    public int FanficsCount { get; set; }
    public int ChaptersCount { get; set; }
    public int MediaCount { get; set; }
    public long TotalMediaBytes { get; set; }
    public int PendingClaimsCount { get; set; }
    public int ActiveOverridesCount { get; set; }
    public List<AppSetting> KeyValueSettings { get; set; } = [];
    public string? Message { get; set; }

    [BindProperty] public int PowDifficulty { get; set; } = 1;
    [BindProperty] public int PowMemoryKb { get; set; } = 8192;
    [BindProperty] public int PowIterations { get; set; } = 2;
    [BindProperty] public int PowParallelism { get; set; } = 1;
    [BindProperty] public string ChallengePaths { get; set; } = string.Empty;
    [BindProperty] public bool RequireBodyHashHeader { get; set; }
    [BindProperty] public int DefaultUserQuotaMb { get; set; } = 20;
    [BindProperty] public string? SettingKey { get; set; }
    [BindProperty] public string? SettingValue { get; set; }
    [BindProperty] public string? SettingDescription { get; set; }

    public async Task<IActionResult> OnPostSetKvAsync(CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(SettingKey))
        {
            await appSettings.SetAsync(SettingKey, SettingValue ?? string.Empty, SettingDescription, ct);
            Message = $"Параметр '{SettingKey}' сохранён в таблице AppSettings.";
        }
        await OnGetAsync(ct);
        return Page();
    }

    public async Task OnGetAsync(CancellationToken ct)
    {
        await LoadStatsAsync(ct);
        var s = await settingsService.GetAsync(ct);
        PowDifficulty = s.PowDifficulty;
        PowMemoryKb = s.PowMemoryKb;
        PowIterations = s.PowIterations;
        PowParallelism = s.PowParallelism;
        ChallengePaths = s.ChallengePaths;
        RequireBodyHashHeader = s.RequireBodyHashHeader;
        DefaultUserQuotaMb = (int)Math.Max(1, s.DefaultUserQuotaBytes / (1024 * 1024));
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var row = await db.SecuritySettings.FirstOrDefaultAsync(s => s.Id == 1, ct);
        if (row is null)
        {
            row = new SecuritySettings { Id = 1 };
            db.SecuritySettings.Add(row);
        }

        row.PowDifficulty = Math.Clamp(PowDifficulty, 1, 4);
        row.PowMemoryKb = Math.Clamp(PowMemoryKb, 1024, 65536);
        row.PowIterations = Math.Clamp(PowIterations, 1, 6);
        row.PowParallelism = Math.Clamp(PowParallelism, 1, 4);
        row.ChallengePaths = ChallengePaths?.Trim() ?? string.Empty;
        row.RequireBodyHashHeader = RequireBodyHashHeader;
        row.DefaultUserQuotaBytes = Math.Clamp(DefaultUserQuotaMb, 1, 1024) * 1024L * 1024L;
        row.UpdatedById = User.FindFirstValue(ClaimTypes.NameIdentifier);
        row.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        settingsService.Invalidate();
        Message = "Настройки безопасности и челленджей сохранены.";
        await LoadStatsAsync(ct);
        return Page();
    }

    private async Task LoadStatsAsync(CancellationToken ct)
    {
        UsersCount = await db.Users.CountAsync(ct);
        FanficsCount = await db.Fanfics.CountAsync(ct);
        ChaptersCount = await db.Chapters.CountAsync(ct);
        MediaCount = await db.MediaAssets.CountAsync(ct);
        TotalMediaBytes = await db.MediaAssets.SumAsync(m => (long?)m.SizeBytes, ct) ?? 0;
        PendingClaimsCount = await db.SlugClaimRequests.CountAsync(r => r.Status == ClaimStatus.Pending, ct);
        ActiveOverridesCount = await db.UserPermissionOverrides.CountAsync(ct);
        KeyValueSettings = await db.AppSettings.AsNoTracking().OrderBy(s => s.Key).ToListAsync(ct);
    }
}
