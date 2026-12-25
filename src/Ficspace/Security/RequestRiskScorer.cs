namespace Ficspace.Security;

public enum RiskLevel
{
    Low = 0,
    Medium = 1,
    High = 2
}

public sealed record RiskAssessment(RiskLevel Level, int Score, IReadOnlyList<string> Signals);

public static class RequestRiskScorer
{
    private static readonly string[] AutomationMarkers =
    [
        "curl/", "wget/", "python-requests", "aiohttp", "go-http-client",
        "scrapy", "headlesschrome", "phantomjs", "puppeteer", "playwright",
        "selenium", "node-fetch", "axios/"
    ];

    public static RiskAssessment Assess(
        string? userAgent,
        string? acceptLanguage,
        string? secFetchMode,
        bool invalidSignatureOrCaptcha,
        bool recentRateLimitHit,
        bool isAuthenticated)
    {
        var score = 0;
        var signals = new List<string>();

        if (invalidSignatureOrCaptcha)
        {
            score += 60;
            signals.Add("invalid_challenge_or_captcha");
        }

        if (recentRateLimitHit)
        {
            score += 40;
            signals.Add("rate_limit_hit");
        }

        if (string.IsNullOrWhiteSpace(userAgent))
        {
            score += 35;
            signals.Add("missing_user_agent");
        }
        else
        {
            var ua = userAgent.ToLowerInvariant();
            if (AutomationMarkers.Any(ua.Contains))
            {
                score += 45;
                signals.Add("automation_user_agent");
            }
        }

        if (string.IsNullOrWhiteSpace(acceptLanguage))
        {
            score += 15;
            signals.Add("missing_accept_language");
        }

        if (string.IsNullOrWhiteSpace(secFetchMode))
        {
            score += 10;
            signals.Add("missing_sec_fetch");
        }

        if (isAuthenticated && !invalidSignatureOrCaptcha && !recentRateLimitHit)
        {
            score = Math.Max(0, score - 20);
        }

        var level = score switch
        {
            >= 50 => RiskLevel.High,
            >= 20 => RiskLevel.Medium,
            _ => RiskLevel.Low
        };

        return new RiskAssessment(level, score, signals);
    }
}
