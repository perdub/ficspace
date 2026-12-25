using System.Text.RegularExpressions;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Services;

public sealed record QuotaStatus(string BilledUserId, long UsedBytes, long LimitBytes)
{
    public long RemainingBytes => Math.Max(0, LimitBytes - UsedBytes);
    public bool CanFit(long incomingBytes) => UsedBytes + incomingBytes <= LimitBytes;
}

public interface IUserQuotaService
{
    Task<QuotaStatus> GetQuotaAsync(string billedUserId, CancellationToken ct = default);
    Task<bool> CanUserUploadToFanficAsync(int fanficId, string userId, bool isAdmin, CancellationToken ct = default);
    Task<bool> CanUserEditFanficAsync(int fanficId, string userId, bool isAdmin, CancellationToken ct = default);
    Task<string> ResolveBillingUserIdAsync(string uploaderUserId, int? fanficId, CancellationToken ct = default);
    Task<List<Guid>> FindDisallowedMediaRefsAsync(string rawContent, Fanfic fanfic, CancellationToken ct = default);
}

public sealed partial class UserQuotaService(AppDbContext db, StorageOptions options) : IUserQuotaService
{
    public async Task<QuotaStatus> GetQuotaAsync(string billedUserId, CancellationToken ct = default)
    {
        var userLimit = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == billedUserId)
            .Select(u => u.StorageQuotaBytes)
            .FirstOrDefaultAsync(ct);

        var limit = userLimit ?? options.DefaultUserQuotaBytes;
        var used = await db.MediaAssets
            .AsNoTracking()
            .Where(m => m.BilledToUserId == billedUserId && m.Status != MediaStatus.Blocked)
            .SumAsync(m => (long?)m.SizeBytes, ct) ?? 0L;

        return new QuotaStatus(billedUserId, used, limit);
    }

    public async Task<bool> CanUserUploadToFanficAsync(int fanficId, string userId, bool isAdmin, CancellationToken ct = default)
    {
        if (isAdmin) return true;
        var fic = await db.Fanfics
            .AsNoTracking()
            .Include(f => f.CoAuthors)
            .FirstOrDefaultAsync(f => f.Id == fanficId, ct);

        if (fic is null) return false;
        if (fic.AuthorId == userId) return true;
        return fic.CoAuthors.Any(c => c.UserId == userId && c.CanManageMedia);
    }

    public async Task<bool> CanUserEditFanficAsync(int fanficId, string userId, bool isAdmin, CancellationToken ct = default)
    {
        if (isAdmin) return true;
        var fic = await db.Fanfics
            .AsNoTracking()
            .Include(f => f.CoAuthors)
            .FirstOrDefaultAsync(f => f.Id == fanficId, ct);

        if (fic is null) return false;
        if (fic.AuthorId == userId) return true;
        return fic.CoAuthors.Any(c => c.UserId == userId && c.CanEditChapters);
    }

    public async Task<string> ResolveBillingUserIdAsync(string uploaderUserId, int? fanficId, CancellationToken ct = default)
    {
        if (fanficId is null)
            return uploaderUserId;

        var ownerId = await db.Fanfics
            .AsNoTracking()
            .Where(f => f.Id == fanficId.Value)
            .Select(f => f.AuthorId)
            .FirstOrDefaultAsync(ct);

        // If uploaded to a fanfic (even by a co-author), ALWAYS bill the fanfic owner
        return ownerId ?? uploaderUserId;
    }

    /// <summary>
    /// Prevents quota bypass by embedding /media/{guid} belonging to another user or fanfic.
    /// A chapter may only reference media belonging to this fanfic or unassigned media billed to the fanfic owner.
    /// </summary>
    public async Task<List<Guid>> FindDisallowedMediaRefsAsync(string rawContent, Fanfic fanfic, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawContent))
            return [];

        var referencedIds = MediaRefRegex()
            .Matches(rawContent)
            .Select(m => Guid.TryParse(m.Groups["id"].Value, out var g) ? g : Guid.Empty)
            .Where(g => g != Guid.Empty)
            .Distinct()
            .ToList();

        if (referencedIds.Count == 0)
            return [];

        var assets = await db.MediaAssets
            .AsNoTracking()
            .Where(m => referencedIds.Contains(m.Id))
            .Select(m => new { m.Id, m.FanficId, m.BilledToUserId, m.Status })
            .ToListAsync(ct);

        var allowed = assets
            .Where(a => a.Status != MediaStatus.Blocked
                        && (a.FanficId == fanfic.Id
                            || (a.FanficId == null && a.BilledToUserId == fanfic.AuthorId)))
            .Select(a => a.Id)
            .ToHashSet();

        return referencedIds.Where(id => !allowed.Contains(id)).ToList();
    }

    [GeneratedRegex(@"/media/(?<id>[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})")]
    private static partial Regex MediaRefRegex();
}
