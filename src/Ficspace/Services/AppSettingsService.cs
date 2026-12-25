using Ficspace.Data;
using Ficspace.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Ficspace.Services;

public static class SettingKeys
{
    public const string DefaultUserQuotaBytes = "storage.user_quota_bytes";
    public const string MaxImageBytes = "storage.max_image_bytes";
    public const string MaxAudioBytes = "storage.max_audio_bytes";
    public const string ExternalCacheMaxBytes = "storage.external_cache_max_bytes";
    public const string ExternalCacheTtlDays = "storage.external_cache_ttl_days";
    public const string PowDifficulty = "security.pow_difficulty";
    public const string PowMemoryKb = "security.pow_memory_kb";
    public const string PowIterations = "security.pow_iterations";
    public const string PowParallelism = "security.pow_parallelism";
    public const string RequireBodyHash = "security.require_body_hash";
    public const string GoogleClientId = "oauth.google_client_id";
    public const string GoogleClientSecret = "oauth.google_client_secret";
    public const string TurnstileSiteKey = "captcha.turnstile_site_key";
    public const string TurnstileSecretKey = "captcha.turnstile_secret_key";
}

public interface IAppSettingsService
{
    Task<Dictionary<string, string>> GetAllMapAsync(CancellationToken ct = default);
    Task<string> GetStringAsync(string key, string fallback = "", CancellationToken ct = default);
    Task<long> GetLongAsync(string key, long fallback, CancellationToken ct = default);
    Task<int> GetIntAsync(string key, int fallback, CancellationToken ct = default);
    Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken ct = default);
    Task SetAsync(string key, string value, string? description = null, CancellationToken ct = default);
    void Invalidate();
}

public sealed class AppSettingsService(IServiceScopeFactory scopeFactory, IMemoryCache cache) : IAppSettingsService
{
    private const string CacheKey = "ficspace:app-settings-map";

    public async Task<Dictionary<string, string>> GetAllMapAsync(CancellationToken ct = default)
    {
        if (cache.TryGetValue(CacheKey, out Dictionary<string, string>? cached) && cached is not null)
            return cached;

        Dictionary<string, string> map;
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            map = await db.AppSettings.AsNoTracking().ToDictionaryAsync(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase, ct);
        }
        catch
        {
            map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        cache.Set(CacheKey, map, TimeSpan.FromSeconds(15));
        return map;
    }

    public async Task<string> GetStringAsync(string key, string fallback = "", CancellationToken ct = default)
    {
        var map = await GetAllMapAsync(ct);
        return map.TryGetValue(key, out var val) && !string.IsNullOrEmpty(val) ? val : fallback;
    }

    public async Task<long> GetLongAsync(string key, long fallback, CancellationToken ct = default) =>
        long.TryParse(await GetStringAsync(key, string.Empty, ct), out var v) ? v : fallback;

    public async Task<int> GetIntAsync(string key, int fallback, CancellationToken ct = default) =>
        int.TryParse(await GetStringAsync(key, string.Empty, ct), out var v) ? v : fallback;

    public async Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken ct = default) =>
        bool.TryParse(await GetStringAsync(key, string.Empty, ct), out var v) ? v : fallback;

    public async Task SetAsync(string key, string value, string? description = null, CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.AppSettings.FirstOrDefaultAsync(x => x.Key == key, ct);
        if (row is null)
        {
            db.AppSettings.Add(new AppSetting
            {
                Key = key.Trim(),
                Value = value.Trim(),
                Description = description,
                UpdatedAt = DateTimeOffset.UtcNow
            });
        }
        else
        {
            row.Value = value.Trim();
            if (description is not null) row.Description = description;
            row.UpdatedAt = DateTimeOffset.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        Invalidate();
    }

    public void Invalidate() => cache.Remove(CacheKey);
}
