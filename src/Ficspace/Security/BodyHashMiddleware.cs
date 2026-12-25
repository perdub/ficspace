using System.Security.Cryptography;
using System.Text;

namespace Ficspace.Security;

public sealed class BodyHashMiddleware(RequestDelegate next)
{
    private const string HourPrefix = "fs-bh|";

    public static string ComputeParamName(DateTimeOffset utcNow)
    {
        var hourKey = $"{HourPrefix}{utcNow.UtcDateTime:yyyy-MM-ddTHH}";
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(hourKey)))[..8];
    }

    public static string? ExtractBodyHashParam(IQueryCollection query, DateTimeOffset utcNow)
    {
        var currentKey = ComputeParamName(utcNow);
        if (query.TryGetValue(currentKey, out var currentVal) && !string.IsNullOrWhiteSpace(currentVal))
            return currentVal.ToString();

        // Allow previous UTC hour to avoid race conditions around hour rollover
        var prevKey = ComputeParamName(utcNow.AddHours(-1));
        if (query.TryGetValue(prevKey, out var prevVal) && !string.IsNullOrWhiteSpace(prevVal))
            return prevVal.ToString();

        return null;
    }

    public async Task InvokeAsync(HttpContext context, ISecuritySettingsService settingsService)
    {
        if (HttpMethods.IsPost(context.Request.Method)
            || HttpMethods.IsPut(context.Request.Method)
            || HttpMethods.IsPatch(context.Request.Method))
        {
            var isApiJson = context.Request.Path.StartsWithSegments("/api")
                            && context.Request.ContentType?.Contains("application/json", StringComparison.OrdinalIgnoreCase) == true;

            if (isApiJson)
            {
                var provided = ExtractBodyHashParam(context.Request.Query, DateTimeOffset.UtcNow);
                var settings = await settingsService.GetAsync(context.RequestAborted);

                if (string.IsNullOrWhiteSpace(provided))
                {
                    if (settings.RequireBodyHashHeader)
                    {
                        context.Response.StatusCode = StatusCodes.Status400BadRequest;
                        await context.Response.WriteAsJsonAsync(new { error = "Invalid request signature." });
                        return;
                    }
                }
                else
                {
                    context.Request.EnableBuffering();
                    using var ms = new MemoryStream();
                    await context.Request.Body.CopyToAsync(ms, context.RequestAborted);
                    context.Request.Body.Position = 0;

                    var actualHex = Convert.ToHexStringLower(SHA256.HashData(ms.ToArray()));
                    if (!VerifyHexEquals(actualHex, provided.Trim().ToLowerInvariant()))
                    {
                        context.Response.StatusCode = StatusCodes.Status400BadRequest;
                        await context.Response.WriteAsJsonAsync(new { error = "Body integrity check failed." });
                        return;
                    }
                }
            }
        }

        await next(context);
    }

    public static bool VerifyHexEquals(string expectedHex, string providedHex)
    {
        if (expectedHex.Length != providedHex.Length)
            return false;

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expectedHex),
            Encoding.ASCII.GetBytes(providedHex));
    }
}
