using System.Security.Claims;
using Ficspace.Data;
using Ficspace.Data.Entities;
using Ficspace.Security;
using Ficspace.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Ficspace.Endpoints;

public sealed record ExternalMediaRequest(string Url, string? Title, int? FanficId, int? ChapterId);
public sealed record PreviewRequest(string Content, int? FanficId);
public sealed record BookmarkRequest(BookmarkKind Kind);

public static class AppEndpoints
{
    public static void MapFicspaceEndpoints(this WebApplication app)
    {
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

        app.MapGet("/health/ready", async (AppDbContext db, CancellationToken ct) =>
        {
            var canConnect = await db.Database.CanConnectAsync(ct);
            return canConnect
                ? Results.Ok(new { status = "ready", db = "ok" })
                : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        });

        app.MapGet("/api/challenge", (HttpContext http, IPowService pow, bool? retry) =>
        {
            var assessment = RequestRiskScorer.Assess(
                http.Request.Headers.UserAgent.ToString(),
                http.Request.Headers.AcceptLanguage.ToString(),
                http.Request.Headers["Sec-Fetch-Mode"].ToString(),
                invalidSignatureOrCaptcha: retry == true,
                recentRateLimitHit: false,
                isAuthenticated: http.User.Identity?.IsAuthenticated == true);

            return Results.Ok(new
            {
                risk = assessment.Level.ToString().ToLowerInvariant(),
                challenge = pow.CreateChallenge(assessment.Level)
            });
        }).RequireRateLimiting("api");

        app.MapPost("/api/markdown/preview", async (
            PreviewRequest req,
            AppDbContext db,
            IContentRenderer renderer,
            CancellationToken ct) =>
        {
            Dictionary<int, (string FicSlug, int Order)>? chapterLookup = null;
            if (req.FanficId is int fid)
            {
                var ficSlug = await db.Fanfics.AsNoTracking()
                    .Where(f => f.Id == fid)
                    .Select(f => f.Slug)
                    .FirstOrDefaultAsync(ct);
                if (ficSlug is not null)
                {
                    var items = await db.Chapters.AsNoTracking()
                        .Where(c => c.FanficId == fid)
                        .Select(c => new { c.Id, c.OrderIndex })
                        .ToListAsync(ct);
                    chapterLookup = items.ToDictionary(x => x.Id, x => (ficSlug, x.OrderIndex));
                }
            }

            var html = renderer.Render(req.Content ?? string.Empty, cid =>
            {
                if (chapterLookup is not null && chapterLookup.TryGetValue(cid, out var info))
                    return $"/read/{info.FicSlug}/{info.Order}";
                return null;
            });
            return Results.Ok(new { html, wordCount = renderer.CountWords(html) });
        }).RequireAuthorization();

        app.MapGet("/api/media/quota", async (
            int? fanficId,
            HttpContext http,
            IUserQuotaService quota,
            CancellationToken ct) =>
        {
            var userId = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId is null) return Results.Unauthorized();

            var isAdmin = http.User.IsInRole(Roles.Admin);
            if (fanficId is int fid && !await quota.CanUserUploadToFanficAsync(fid, userId, isAdmin, ct))
                return Results.Forbid();

            var billedUserId = await quota.ResolveBillingUserIdAsync(userId, fanficId, ct);
            var status = await quota.GetQuotaAsync(billedUserId, ct);
            return Results.Ok(new
            {
                billedUserId = status.BilledUserId,
                usedBytes = status.UsedBytes,
                limitBytes = status.LimitBytes,
                remainingBytes = status.RemainingBytes
            });
        }).RequireAuthorization();

        app.MapDelete("/api/media/{id:guid}", async (
            Guid id,
            HttpContext http,
            AppDbContext db,
            IFileStorageService storage,
            IAntiforgery antiforgery,
            CancellationToken ct) =>
        {
            await antiforgery.ValidateRequestAsync(http);
            var userId = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId is null) return Results.Unauthorized();

            var asset = await db.MediaAssets.Include(m => m.Fanfic).FirstOrDefaultAsync(m => m.Id == id, ct);
            if (asset is null) return Results.NotFound();

            var isAdmin = http.User.IsInRole(Roles.Admin);
            var isOwner = asset.BilledToUserId == userId || asset.OwnerId == userId || asset.Fanfic?.AuthorId == userId;
            if (!isOwner && !isAdmin) return Results.Forbid();

            storage.DeleteIfExists(asset.StorageKey, isCache: false);
            storage.DeleteIfExists(asset.CachedStorageKey, isCache: true);
            db.MediaAssets.Remove(asset);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { deleted = id });
        }).RequireAuthorization().DisableAntiforgery();

        app.MapPost("/api/media/upload", async (
            HttpContext http,
            AppDbContext db,
            IFileStorageService storage,
            IUserQuotaService quota,
            IScopeService scopes,
            IAntiforgery antiforgery,
            CancellationToken ct) =>
        {
            await antiforgery.ValidateRequestAsync(http);
            var userId = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId is null) return Results.Unauthorized();

            var decision = await scopes.ConsumeAsync(userId, Scopes.MediaUpload, ct);
            if (!decision.Allowed)
                return Results.Json(new { error = decision.Reason }, statusCode: StatusCodes.Status429TooManyRequests);

            var form = await http.Request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
            if (file is null || file.Length == 0)
                return Results.BadRequest(new { error = "Файл не передан." });

            int? fanficId = int.TryParse(form["fanficId"], out var fid) ? fid : null;
            int? chapterId = int.TryParse(form["chapterId"], out var cid) ? cid : null;
            var requestedKind = form["kind"].ToString();

            var isAdmin = http.User.IsInRole(Roles.Admin);
            if (fanficId is int targetFicId && !await quota.CanUserUploadToFanficAsync(targetFicId, userId, isAdmin, ct))
                return Results.Json(new { error = "Нет прав на загрузку медиа в этот фанфик." }, statusCode: StatusCodes.Status403Forbidden);

            // Always charge the fanfic owner's quota (even if uploaded by a co-author)
            var billedUserId = await quota.ResolveBillingUserIdAsync(userId, fanficId, ct);
            var quotaStatus = await quota.GetQuotaAsync(billedUserId, ct);
            if (!quotaStatus.CanFit(file.Length))
            {
                var usedMb = quotaStatus.UsedBytes / (1024.0 * 1024.0);
                var limitMb = quotaStatus.LimitBytes / (1024.0 * 1024.0);
                return Results.Json(
                    new { error = $"Превышена квота владельца ({usedMb:F1} / {limitMb:F1} МБ). Удалите старые файлы или уменьшите размер." },
                    statusCode: StatusCodes.Status413PayloadTooLarge);
            }

            SavedMediaResult saved;
            try
            {
                await using var stream = file.OpenReadStream();
                saved = await storage.SaveLocalUploadAsync(stream, file.Length, ct);
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }

            var finalKind = requestedKind switch
            {
                "cover" when saved.Info.Kind == MediaKind.Image => MediaKind.Cover,
                "avatar" when saved.Info.Kind == MediaKind.Image => MediaKind.Avatar,
                _ => saved.Info.Kind
            };

            var asset = new MediaAsset
            {
                OwnerId = userId,
                BilledToUserId = billedUserId,
                FanficId = fanficId,
                ChapterId = chapterId,
                SourceType = MediaSourceType.Local,
                Kind = finalKind,
                Status = MediaStatus.Ready,
                OriginalName = Path.GetFileName(file.FileName),
                DetectedContentType = saved.Info.ContentType,
                SizeBytes = saved.SizeBytes,
                StorageKey = saved.StorageKey,
                HeaderVerifiedAt = DateTimeOffset.UtcNow
            };

            db.MediaAssets.Add(asset);
            await db.SaveChangesAsync(ct);

            var url = $"/media/{asset.Id}";
            var markdown = finalKind == MediaKind.Audio
                ? $"::audio[{Path.GetFileNameWithoutExtension(asset.OriginalName)}]({url})"
                : $"![{Path.GetFileNameWithoutExtension(asset.OriginalName)}]({url})";

            return Results.Ok(new
            {
                id = asset.Id,
                url,
                kind = finalKind.ToString().ToLowerInvariant(),
                contentType = asset.DetectedContentType,
                billedUserId,
                usedBytes = quotaStatus.UsedBytes + asset.SizeBytes,
                limitBytes = quotaStatus.LimitBytes,
                markdown
            });
        }).RequireAuthorization().DisableAntiforgery();

        app.MapPost("/api/media/external", async (
            ExternalMediaRequest req,
            HttpContext http,
            AppDbContext db,
            IFileStorageService storage,
            IUserQuotaService quota,
            StorageOptions storageOptions,
            IScopeService scopes,
            IAntiforgery antiforgery,
            CancellationToken ct) =>
        {
            await antiforgery.ValidateRequestAsync(http);
            var userId = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId is null) return Results.Unauthorized();

            var decision = await scopes.ConsumeAsync(userId, Scopes.MediaExternal, ct);
            if (!decision.Allowed)
                return Results.Json(new { error = decision.Reason }, statusCode: StatusCodes.Status429TooManyRequests);

            var isAdmin = http.User.IsInRole(Roles.Admin);
            if (req.FanficId is int targetFicId && !await quota.CanUserUploadToFanficAsync(targetFicId, userId, isAdmin, ct))
                return Results.Json(new { error = "Нет прав на добавление медиа в этот фанфик." }, statusCode: StatusCodes.Status403Forbidden);

            var billedUserId = await quota.ResolveBillingUserIdAsync(userId, req.FanficId, ct);
            var quotaStatus = await quota.GetQuotaAsync(billedUserId, ct);
            if (quotaStatus.RemainingBytes <= 0)
            {
                var limitMb = quotaStatus.LimitBytes / (1024.0 * 1024.0);
                return Results.Json(
                    new { error = $"Квота владельца ({limitMb:F1} МБ) полностью исчерпана." },
                    statusCode: StatusCodes.Status413PayloadTooLarge);
            }

            SavedMediaResult cached;
            try
            {
                cached = await storage.FetchAndCacheExternalAsync(req.Url, ct);
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }

            if (!quotaStatus.CanFit(cached.SizeBytes))
            {
                storage.DeleteIfExists(cached.StorageKey, isCache: true);
                var usedMb = quotaStatus.UsedBytes / (1024.0 * 1024.0);
                var limitMb = quotaStatus.LimitBytes / (1024.0 * 1024.0);
                return Results.Json(
                    new { error = $"Внешний файл не помещается в квоту владельца ({usedMb:F1} / {limitMb:F1} МБ)." },
                    statusCode: StatusCodes.Status413PayloadTooLarge);
            }

            var label = string.IsNullOrWhiteSpace(req.Title) ? "Внешнее медиа" : req.Title.Trim();
            var asset = new MediaAsset
            {
                OwnerId = userId,
                BilledToUserId = billedUserId,
                FanficId = req.FanficId,
                ChapterId = req.ChapterId,
                SourceType = MediaSourceType.External,
                Kind = cached.Info.Kind,
                Status = MediaStatus.Ready,
                OriginalName = label,
                DetectedContentType = cached.Info.ContentType,
                SizeBytes = cached.SizeBytes,
                ExternalUrl = req.Url.Trim(),
                CachedStorageKey = cached.StorageKey,
                CacheExpiresAt = DateTimeOffset.UtcNow.AddDays(storageOptions.ExternalCacheTtlDays),
                HeaderVerifiedAt = DateTimeOffset.UtcNow
            };

            db.MediaAssets.Add(asset);
            await db.SaveChangesAsync(ct);

            var url = $"/media/{asset.Id}";
            var markdown = asset.Kind == MediaKind.Audio
                ? $"::audio[{label}]({url})"
                : $"![{label}]({url})";

            return Results.Ok(new
            {
                id = asset.Id,
                url,
                kind = asset.Kind.ToString().ToLowerInvariant(),
                contentType = asset.DetectedContentType,
                billedUserId,
                usedBytes = quotaStatus.UsedBytes + asset.SizeBytes,
                limitBytes = quotaStatus.LimitBytes,
                markdown
            });
        }).RequireAuthorization().DisableAntiforgery();

        app.MapGet("/media/{id:guid}", async (
            Guid id,
            string? t,
            string? ct,
            HttpContext http,
            AppDbContext db,
            IFileStorageService storage,
            StorageOptions storageOptions,
            CancellationToken cancellationToken) =>
        {
            var asset = await db.MediaAssets
                .Include(m => m.Fanfic)
                .Include(m => m.Chapter)
                .FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

            if (asset is null || asset.Status == MediaStatus.Blocked)
                return Results.NotFound();

            var viewerId = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
            var isMod = http.User.IsInRole(Roles.Admin) || http.User.IsInRole(Roles.Moderator);

            // Enforce visibility when attached to a private/unlisted chapter or fanfic
            if (asset.Fanfic is not null && asset.Chapter is not null)
            {
                if (!ContentAccessService.CanViewChapter(asset.Fanfic, asset.Chapter, viewerId, isMod, t, ct))
                    return Results.NotFound();
            }
            else if (asset.Fanfic is not null && asset.Kind != MediaKind.Cover)
            {
                if (!ContentAccessService.CanViewFanfic(asset.Fanfic, viewerId, isMod, t))
                    return Results.NotFound();
            }

            var path = storage.ResolvePhysicalPath(asset);

            // Refresh expired external cache lazily once
            if (asset.SourceType == MediaSourceType.External
                && !string.IsNullOrWhiteSpace(asset.ExternalUrl)
                && (path is null || (asset.CacheExpiresAt.HasValue && asset.CacheExpiresAt < DateTimeOffset.UtcNow)))
            {
                try
                {
                    var refreshed = await storage.FetchAndCacheExternalAsync(asset.ExternalUrl, cancellationToken);
                    storage.DeleteIfExists(asset.CachedStorageKey, isCache: true);
                    asset.CachedStorageKey = refreshed.StorageKey;
                    asset.DetectedContentType = refreshed.Info.ContentType;
                    asset.SizeBytes = refreshed.SizeBytes;
                    asset.HeaderVerifiedAt = DateTimeOffset.UtcNow;
                    asset.CacheExpiresAt = DateTimeOffset.UtcNow.AddDays(storageOptions.ExternalCacheTtlDays);
                    asset.Status = MediaStatus.Ready;
                    await db.SaveChangesAsync(cancellationToken);
                    path = storage.ResolvePhysicalPath(asset);
                }
                catch
                {
                    asset.FailCount++;
                    if (path is null)
                    {
                        asset.Status = MediaStatus.Failed;
                        await db.SaveChangesAsync(cancellationToken);
                        return Results.NotFound();
                    }
                    await db.SaveChangesAsync(cancellationToken);
                }
            }

            if (path is null)
                return Results.NotFound();

            http.Response.Headers.CacheControl = "public, max-age=86400";
            http.Response.Headers["X-Content-Type-Options"] = "nosniff";
            return Results.File(path, asset.DetectedContentType, enableRangeProcessing: true);
        });

        app.MapPost("/api/fics/{id:int}/bookmark", async (
            int id,
            BookmarkRequest req,
            HttpContext http,
            AppDbContext db,
            IAntiforgery antiforgery,
            CancellationToken ct) =>
        {
            await antiforgery.ValidateRequestAsync(http);
            var userId = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId is null) return Results.Unauthorized();

            var exists = await db.Bookmarks.FirstOrDefaultAsync(
                b => b.UserId == userId && b.FanficId == id && b.Kind == req.Kind, ct);

            bool active;
            if (exists is not null)
            {
                db.Bookmarks.Remove(exists);
                active = false;
            }
            else
            {
                db.Bookmarks.Add(new Bookmark { UserId = userId, FanficId = id, Kind = req.Kind });
                active = true;
            }

            await db.SaveChangesAsync(ct);
            var count = await db.Bookmarks.CountAsync(b => b.FanficId == id && b.Kind == req.Kind, ct);
            return Results.Ok(new { active, count });
        }).RequireAuthorization().DisableAntiforgery();
    }
}
