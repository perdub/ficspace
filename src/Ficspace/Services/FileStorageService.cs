using System.Net.Http.Headers;
using Ficspace.Data.Entities;

namespace Ficspace.Services;

public sealed class StorageOptions
{
    public string DataPath { get; set; } = "App_Data";
    public string UploadsPath
    {
        get => field ?? Path.Combine(DataPath, "uploads");
        set => field = value;
    }
    public string ExternalCachePath
    {
        get => field ?? Path.Combine(DataPath, "media-cache");
        set => field = value;
    }
    public long DefaultUserQuotaBytes { get; set; } = 20 * 1024 * 1024; // 20 MB per user
    public long MaxImageBytes { get; set; } = 5 * 1024 * 1024;
    public long MaxAudioBytes { get; set; } = 25 * 1024 * 1024;
    public long ExternalCacheMaxBytes { get; set; } = 2L * 1024 * 1024 * 1024;
    public int ExternalCacheTtlDays { get; set; } = 7;
}

public sealed record SavedMediaResult(string StorageKey, DetectedMediaInfo Info, long SizeBytes);

public interface IFileStorageService
{
    Task<SavedMediaResult> SaveLocalUploadAsync(Stream input, long declaredSize, CancellationToken ct);
    Task<SavedMediaResult> FetchAndCacheExternalAsync(string rawUrl, CancellationToken ct);
    string? ResolvePhysicalPath(MediaAsset asset);
    void DeleteIfExists(string? storageKey, bool isCache);
}

public sealed class FileStorageService : IFileStorageService
{
    private readonly StorageOptions _options;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<FileStorageService> _logger;

    public FileStorageService(StorageOptions options, IHttpClientFactory httpClientFactory, ILogger<FileStorageService> logger)
    {
        _options = options;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        Directory.CreateDirectory(_options.UploadsPath);
        Directory.CreateDirectory(_options.ExternalCachePath);
    }

    public async Task<SavedMediaResult> SaveLocalUploadAsync(Stream input, long declaredSize, CancellationToken ct)
    {
        if (declaredSize <= 0)
            throw new InvalidOperationException("Файл пустой.");

        var maxOverall = Math.Max(_options.MaxImageBytes, _options.MaxAudioBytes);
        if (declaredSize > maxOverall)
            throw new InvalidOperationException("Файл превышает допустимый размер.");

        var header = new byte[32];
        var readHeader = await ReadExactlyUpToAsync(input, header, ct);
        var info = MagicBytesValidator.Detect(header.AsSpan(0, readHeader))
            ?? throw new InvalidOperationException("Неподдерживаемый или повреждённый формат файла (проверка заголовка не пройдена).");

        var kindLimit = info.Kind == MediaKind.Image ? _options.MaxImageBytes : _options.MaxAudioBytes;
        var key = $"{Guid.NewGuid():N}{info.Extension}";
        var fullPath = Path.Combine(_options.UploadsPath, key);

        long total = 0;
        try
        {
            await using var fs = File.Create(fullPath);
            await fs.WriteAsync(header.AsMemory(0, readHeader), ct);
            total = readHeader;

            var buffer = new byte[81920];
            int n;
            while ((n = await input.ReadAsync(buffer, ct)) > 0)
            {
                total += n;
                if (total > kindLimit)
                    throw new InvalidOperationException($"Превышен лимит размера для {(info.Kind == MediaKind.Image ? "изображения" : "аудио")}.");
                await fs.WriteAsync(buffer.AsMemory(0, n), ct);
            }
        }
        catch
        {
            if (File.Exists(fullPath)) File.Delete(fullPath);
            throw;
        }

        return new SavedMediaResult(key, info, total);
    }

    public async Task<SavedMediaResult> FetchAndCacheExternalAsync(string rawUrl, CancellationToken ct)
    {
        if (!ExternalMediaGuard.TryValidateUrlSyntax(rawUrl, out var currentUri, out var syntaxError) || currentUri is null)
            throw new InvalidOperationException(syntaxError ?? "Некорректный URL.");

        var client = _httpClientFactory.CreateClient("external-media");
        const int maxRedirects = 3;

        for (var hop = 0; hop <= maxRedirects; hop++)
        {
            var dnsCheck = await ExternalMediaGuard.ValidateHostDnsAsync(currentUri.Host, ct);
            if (!dnsCheck.Ok)
                throw new InvalidOperationException(dnsCheck.Error ?? "Домен заблокирован.");

            using var req = new HttpRequestMessage(HttpMethod.Get, currentUri);
            req.Headers.UserAgent.Add(new ProductInfoHeaderValue("FicspaceMediaBot", "1.0"));

            using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

            if ((int)resp.StatusCode is >= 300 and < 400 && resp.Headers.Location is not null)
            {
                if (hop == maxRedirects)
                    throw new InvalidOperationException("Слишком много редиректов.");

                var next = resp.Headers.Location.IsAbsoluteUri
                    ? resp.Headers.Location
                    : new Uri(currentUri, resp.Headers.Location);

                if (!ExternalMediaGuard.TryValidateUrlSyntax(next.ToString(), out var validatedNext, out var nextErr) || validatedNext is null)
                    throw new InvalidOperationException(nextErr ?? "Редирект на запрещённый адрес.");

                currentUri = validatedNext;
                continue;
            }

            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"Внешний сервер вернул HTTP {(int)resp.StatusCode}.");

            var maxOverall = Math.Max(_options.MaxImageBytes, _options.MaxAudioBytes);
            if (resp.Content.Headers.ContentLength is long len && len > maxOverall)
                throw new InvalidOperationException("Внешний файл превышает максимальный размер.");

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            var header = new byte[32];
            var readHeader = await ReadExactlyUpToAsync(stream, header, ct);
            var info = MagicBytesValidator.Detect(header.AsSpan(0, readHeader))
                ?? throw new InvalidOperationException("Заголовок внешнего файла не соответствует разрешённым изображениям или аудио.");

            var kindLimit = info.Kind == MediaKind.Image ? _options.MaxImageBytes : _options.MaxAudioBytes;
            EnsureCacheBudget(kindLimit);

            var key = $"{Guid.NewGuid():N}{info.Extension}";
            var fullPath = Path.Combine(_options.ExternalCachePath, key);
            long total = 0;

            try
            {
                await using var fs = File.Create(fullPath);
                await fs.WriteAsync(header.AsMemory(0, readHeader), ct);
                total = readHeader;

                var buffer = new byte[81920];
                int n;
                while ((n = await stream.ReadAsync(buffer, ct)) > 0)
                {
                    total += n;
                    if (total > kindLimit)
                        throw new InvalidOperationException("Внешний файл превысил лимит размера при скачивании.");
                    await fs.WriteAsync(buffer.AsMemory(0, n), ct);
                }
            }
            catch
            {
                if (File.Exists(fullPath)) File.Delete(fullPath);
                throw;
            }

            return new SavedMediaResult(key, info, total);
        }

        throw new InvalidOperationException("Не удалось загрузить внешний файл.");
    }

    public string? ResolvePhysicalPath(MediaAsset asset)
    {
        var key = asset.SourceType == MediaSourceType.Local ? asset.StorageKey : asset.CachedStorageKey;
        if (string.IsNullOrWhiteSpace(key))
            return null;

        // Protect against path traversal
        var safeFile = Path.GetFileName(key);
        var root = asset.SourceType == MediaSourceType.Local ? _options.UploadsPath : _options.ExternalCachePath;
        var fullPath = Path.Combine(root, safeFile);
        return File.Exists(fullPath) ? fullPath : null;
    }

    public void DeleteIfExists(string? storageKey, bool isCache)
    {
        if (string.IsNullOrWhiteSpace(storageKey)) return;
        var root = isCache ? _options.ExternalCachePath : _options.UploadsPath;
        var fullPath = Path.Combine(root, Path.GetFileName(storageKey));
        if (File.Exists(fullPath)) File.Delete(fullPath);
    }

    private void EnsureCacheBudget(long incomingBytes)
    {
        try
        {
            var dir = new DirectoryInfo(_options.ExternalCachePath);
            var files = dir.GetFiles().OrderBy(f => f.LastAccessTimeUtc).ToList();
            var total = files.Sum(f => f.Length);
            while (total + incomingBytes > _options.ExternalCacheMaxBytes && files.Count > 0)
            {
                var oldest = files[0];
                files.RemoveAt(0);
                total -= oldest.Length;
                oldest.Delete();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to prune external media cache");
        }
    }

    private static async Task<int> ReadExactlyUpToAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), ct);
            if (read == 0) break;
            offset += read;
        }
        return offset;
    }
}
