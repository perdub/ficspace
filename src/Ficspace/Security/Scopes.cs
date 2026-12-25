using Ficspace.Data;
using Ficspace.Data.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Security;

public static class Roles
{
    public const string User = "User";
    public const string Moderator = "Moderator";
    public const string Admin = "Admin";
}

public static class Scopes
{
    public const string FandomCreate = "fandom.create";
    public const string TagCreate = "tag.create";
    public const string FicCreate = "fic.create";
    public const string FicPublish = "fic.publish";
    public const string CommentCreate = "comment.create";
    public const string ForumCreate = "forum.create";
    public const string MessageSend = "message.send";
    public const string MediaUpload = "media.upload";
    public const string MediaExternal = "media.external";
    public const string SlugClaim = "slug.claim";

    public const string ModComments = "mod.comments";
    public const string ModFics = "mod.fics";
    public const string ModMedia = "mod.media";

    public const string AdminScopes = "admin.scopes";
    public const string AdminSlugs = "admin.slugs";
    public const string AdminFandoms = "admin.fandoms";

    public static readonly (string Key, string Description)[] All =
    [
        (FandomCreate, "Создание фандомов"),
        (TagCreate, "Создание тегов"),
        (FicCreate, "Создание фанфиков"),
        (FicPublish, "Публикация фанфиков и глав"),
        (CommentCreate, "Отправка комментариев"),
        (ForumCreate, "Создание тем в форумах фандомов"),
        (MessageSend, "Отправка личных сообщений"),
        (MediaUpload, "Загрузка локальных медиафайлов"),
        (MediaExternal, "Подключение внешних медиафайлов"),
        (SlugClaim, "Подача заявок на короткий адрес"),
        (ModComments, "Модерация комментариев"),
        (ModFics, "Модерация фанфиков"),
        (ModMedia, "Модерация медиафайлов"),
        (AdminScopes, "Управление скоупами и лимитами"),
        (AdminSlugs, "Одобрение коротких адресов"),
        (AdminFandoms, "Управление справочником фандомов")
    ];
}

public sealed record ScopeDecision(bool Allowed, string? Reason, int? RemainingToday, int? DailyLimit);

public interface IScopeService
{
    Task<ScopeDecision> CheckAsync(string userId, string scopeKey, CancellationToken ct = default);
    Task<ScopeDecision> ConsumeAsync(string userId, string scopeKey, CancellationToken ct = default);
}

public sealed class ScopeService(AppDbContext db, UserManager<ApplicationUser> userManager) : IScopeService
{
    public async Task<ScopeDecision> CheckAsync(string userId, string scopeKey, CancellationToken ct = default)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
            return new ScopeDecision(false, "Пользователь не найден.", null, null);
        if (user.IsBanned)
            return new ScopeDecision(false, "Аккаунт заблокирован.", null, null);

        var roles = await userManager.GetRolesAsync(user);
        if (roles.Contains(Roles.Admin))
            return new ScopeDecision(true, null, null, null);

        var now = DateTimeOffset.UtcNow;

        // 1. User-level overrides take precedence (latest active override wins)
        var userOverride = await db.UserPermissionOverrides
            .AsNoTracking()
            .Where(x => x.UserId == userId
                        && x.ScopeKey == scopeKey
                        && (x.ExpiresAt == null || x.ExpiresAt > now))
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);

        bool allowed;
        int? dailyLimit;

        if (userOverride is not null)
        {
            allowed = userOverride.Effect == PermissionEffect.Allow;
            dailyLimit = userOverride.CustomDailyLimit;
            if (!allowed)
                return new ScopeDecision(false, userOverride.Reason ?? "Действие ограничено для вашего аккаунта.", 0, dailyLimit);
        }
        else
        {
            var roleIds = await db.Roles
                .AsNoTracking()
                .Where(r => r.Name != null && roles.Contains(r.Name))
                .Select(r => r.Id)
                .ToListAsync(ct);

            var roleScopes = await db.RoleScopes
                .AsNoTracking()
                .Where(x => roleIds.Contains(x.RoleId) && x.ScopeKey == scopeKey)
                .ToListAsync(ct);

            var allowedScopes = roleScopes.Where(x => x.IsAllowed).ToList();
            if (allowedScopes.Count == 0)
                return new ScopeDecision(false, "Недостаточно прав для этого действия.", 0, 0);

            allowed = true;
            // If any role grants unlimited (null), keep unlimited; otherwise take the highest limit
            dailyLimit = allowedScopes.Any(x => x.DailyLimit == null)
                ? null
                : allowedScopes.Max(x => x.DailyLimit);
        }

        if (dailyLimit is null)
            return new ScopeDecision(allowed, null, null, null);

        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var used = await db.ScopeUsageCounters
            .AsNoTracking()
            .Where(x => x.UserId == userId && x.ScopeKey == scopeKey && x.WindowDate == today)
            .Select(x => x.Count)
            .FirstOrDefaultAsync(ct);

        var remaining = Math.Max(0, dailyLimit.Value - used);
        if (remaining <= 0)
            return new ScopeDecision(false, $"Достигнут суточный лимит ({dailyLimit.Value}).", 0, dailyLimit.Value);

        return new ScopeDecision(true, null, remaining, dailyLimit.Value);
    }

    public async Task<ScopeDecision> ConsumeAsync(string userId, string scopeKey, CancellationToken ct = default)
    {
        var decision = await CheckAsync(userId, scopeKey, ct);
        if (!decision.Allowed || decision.DailyLimit is null)
            return decision;

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var counter = await db.ScopeUsageCounters
            .FirstOrDefaultAsync(x => x.UserId == userId && x.ScopeKey == scopeKey && x.WindowDate == today, ct);

        if (counter is null)
        {
            db.ScopeUsageCounters.Add(new ScopeUsageCounter
            {
                UserId = userId,
                ScopeKey = scopeKey,
                WindowDate = today,
                Count = 1
            });
        }
        else
        {
            counter.Count++;
        }

        await db.SaveChangesAsync(ct);
        var remaining = Math.Max(0, (decision.RemainingToday ?? 1) - 1);
        return decision with { RemainingToday = remaining };
    }
}
