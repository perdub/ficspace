using System.Security.Cryptography;
using System.Text;

namespace Ficspace.Security;

public sealed class BodyHashMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Body-Sha256";

    public async Task InvokeAsync(HttpContext context, ISecuritySettingsService settingsService)
    {
        if (HttpMethods.IsPost(context.Request.Method)
            || HttpMethods.IsPut(context.Request.Method)
            || HttpMethods.IsPatch(context.Request.Method))
        {
            var isApiJson = context.Request.Path.StartsWithSegments("/api")
                            && context.Request.ContentType?.Contains("application/json", StringComparison.OrdinalIgnoreCase) == true;
            var header = context.Request.Headers[HeaderName].FirstOrDefault();

            if (isApiJson)
            {
                var settings = await settingsService.GetAsync(context.RequestAborted);
                if (string.IsNullOrWhiteSpace(header))
                {
                    if (settings.RequireBodyHashHeader)
                    {
                        context.Response.StatusCode = StatusCodes.Status400BadRequest;
                        await context.Response.WriteAsJsonAsync(new { error = $"Missing {HeaderName} header." });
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
                    var providedHex = header.Trim().ToLowerInvariant();
                    if (!VerifyHexEquals(actualHex, providedHex))
                    {
                        context.Response.StatusCode = StatusCodes.Status400BadRequest;
                        await context.Response.WriteAsJsonAsync(new { error = "Body integrity hash mismatch." });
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
