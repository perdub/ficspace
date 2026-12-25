using Ficspace.Data;
using Ficspace.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Ficspace.Security;

public interface ISecuritySettingsService
{
    Task<SecuritySettings> GetAsync(CancellationToken ct = default);
    void Invalidate();
    bool RequiresChallenge(PathString path, SecuritySettings settings);
}

public sealed class SecuritySettingsService(IServiceScopeFactory scopeFactory, IMemoryCache cache, PowOptions powDefaults, Services.StorageOptions storageDefaults)
    : ISecuritySettingsService
{
    private const string CacheKey = "ficspace:security-settings";

    public async Task<SecuritySettings> GetAsync(CancellationToken ct = default)
    {
        if (cache.TryGetValue(CacheKey, out SecuritySettings? cached) && cached is not null)
            return cached;

        SecuritySettings? settings = null;
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            settings = await db.SecuritySettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == 1, ct);
        }
        catch
        {
            // Fallback to config defaults if DB isn't ready yet
        }

        settings ??= new SecuritySettings
        {
            Id = 1,
            PowDifficulty = powDefaults.Difficulty,
            PowMemoryKb = powDefaults.MemoryKb,
            PowIterations = powDefaults.Iterations,
            PowParallelism = powDefaults.Parallelism,
            DefaultUserQuotaBytes = storageDefaults.DefaultUserQuotaBytes
        };

        cache.Set(CacheKey, settings, TimeSpan.FromSeconds(15));
        return settings;
    }

    public void Invalidate() => cache.Remove(CacheKey);

    public bool RequiresChallenge(PathString path, SecuritySettings settings)
    {
        var value = path.Value?.ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrEmpty(value) || string.IsNullOrWhiteSpace(settings.ChallengePaths))
            return false;

        var lines = settings.ChallengePaths
            .Split(['\n', '\r', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return lines.Any(prefix =>
            prefix.StartsWith('/') && value.StartsWith(prefix.ToLowerInvariant(), StringComparison.Ordinal));
    }
}
