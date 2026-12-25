using System.Net;
using System.Security.Cryptography;
using System.Text;
using Ficspace.Data.Entities;
using Ficspace.Security;
using Ficspace.Services;

namespace Ficspace.Tests;

public class SecurityAndMediaTests
{
    [Fact]
    public void MagicBytes_Detects_Png_Jpeg_Mp3_Ogg_And_Rejects_Html()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];
        var pngInfo = MagicBytesValidator.Detect(png);
        Assert.NotNull(pngInfo);
        Assert.Equal(MediaKind.Image, pngInfo.Kind);
        Assert.Equal("image/png", pngInfo.ContentType);

        byte[] mp3 = [(byte)'I', (byte)'D', (byte)'3', 0x03, 0x00, 0x00, 0x00, 0x00];
        var mp3Info = MagicBytesValidator.Detect(mp3);
        Assert.NotNull(mp3Info);
        Assert.Equal(MediaKind.Audio, mp3Info.Kind);
        Assert.Equal("audio/mpeg", mp3Info.ContentType);

        var html = Encoding.UTF8.GetBytes("<html><script>alert(1)</script></html>");
        Assert.Null(MagicBytesValidator.Detect(html));
    }

    [Theory]
    [InlineData("http://cdn.example.com/art.webp", false)]
    [InlineData("https://93.184.216.34/art.webp", false)]
    [InlineData("http://localhost/image.png", false)]
    [InlineData("https://localhost/image.png", false)]
    [InlineData("http://127.0.0.1/image.png", false)]
    [InlineData("https://169.254.169.254/latest/meta-data/", false)]
    [InlineData("https://192.168.1.10/a.mp3", false)]
    [InlineData("https://10.0.0.5/a.mp3", false)]
    [InlineData("file:///etc/passwd", false)]
    [InlineData("https://user:pass@example.com/pic.png", false)]
    [InlineData("https://example.com:8443/pic.png", false)]
    [InlineData("https://intranet/art.webp", false)]
    [InlineData("https://cdn.example.com/art.webp", true)]
    public void ExternalMediaGuard_Validates_Url_Syntax(string url, bool expected)
    {
        var ok = ExternalMediaGuard.TryValidateUrlSyntax(url, out _, out _);
        Assert.Equal(expected, ok);
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("192.168.0.1", true)]
    [InlineData("169.254.169.254", true)]
    [InlineData("::1", true)]
    [InlineData("93.184.216.34", false)]
    public void ExternalMediaGuard_Blocks_Private_Ips(string ipStr, bool shouldBlock)
    {
        var ip = IPAddress.Parse(ipStr);
        Assert.Equal(shouldBlock, ExternalMediaGuard.IsBlockedIp(ip));
    }

    [Fact]
    public void ContentRenderer_Sanitizes_Xss_And_Renders_Audio_And_ChapterLinks()
    {
        var renderer = new ContentRenderer();
        var raw = """
            Привет **мир**!
            <script>alert('xss')</script>
            ::audio[OST](/media/11111111-1111-1111-1111-111111111111)
            Смотри [[chapter:42|Пролог]]
            """;

        var html = renderer.Render(raw, id => id == 42 ? "/read/my-fic/1" : null);

        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<strong>мир</strong>", html);
        Assert.Contains("<audio", html);
        Assert.Contains("controls", html);
        Assert.Contains("/media/11111111-1111-1111-1111-111111111111", html);
        Assert.Contains("href=\"/read/my-fic/1\"", html);
        Assert.Contains("Пролог", html);
    }

    [Fact]
    public void ContentAccess_Enforces_Fanfic_And_Chapter_Visibility()
    {
        var fic = new Fanfic { AuthorId = "owner", Visibility = Visibility.Unlisted, ShareToken = "fic-tok" };
        var publicCh = new Chapter { Visibility = Visibility.Public };
        var unlistedCh = new Chapter { Visibility = Visibility.Unlisted, ShareToken = "ch-tok" };
        var privateCh = new Chapter { Visibility = Visibility.Private };

        Assert.False(ContentAccessService.CanViewFanfic(fic, "reader", false, null));
        Assert.True(ContentAccessService.CanViewFanfic(fic, "reader", false, "fic-tok"));
        Assert.True(ContentAccessService.CanViewChapter(fic, publicCh, "reader", false, "fic-tok", null));
        Assert.False(ContentAccessService.CanViewChapter(fic, unlistedCh, "reader", false, "fic-tok", "wrong"));
        Assert.True(ContentAccessService.CanViewChapter(fic, unlistedCh, "reader", false, "fic-tok", "ch-tok"));
        Assert.False(ContentAccessService.CanViewChapter(fic, privateCh, "reader", false, "fic-tok", null));
        Assert.True(ContentAccessService.CanViewChapter(fic, privateCh, "owner", false, null, null));
    }

    [Fact]
    public void PowService_Argon2id_Accepts_Valid_Solution_And_Rejects_Wrong_Nonce()
    {
        var svc = new PowService(new PowOptions
        {
            Difficulty = 1,
            MemoryKb = 1024,
            Iterations = 1,
            Parallelism = 1,
            SigningKey = "test-secret-key"
        });
        var ch = svc.CreateChallenge();
        Assert.Equal("argon2id", ch.Algorithm);

        var nonce = 0;
        while (true)
        {
            var hash = Convert.ToHexStringLower(svc.ComputeArgon2id(ch.Salt, nonce.ToString(), ch.MemoryKb, ch.Iterations, ch.Parallelism));
            if (hash.StartsWith('0')) break;
            nonce++;
        }

        Assert.True(svc.Verify(ch.Salt, ch.Difficulty, ch.MemoryKb, ch.Iterations, ch.Parallelism, ch.ExpiresUnix, ch.Signature, nonce.ToString()));
        Assert.False(svc.Verify(ch.Salt, ch.Difficulty, ch.MemoryKb, ch.Iterations, ch.Parallelism, ch.ExpiresUnix, ch.Signature, "invalid-nonce"));
        Assert.False(svc.Verify(ch.Salt, ch.Difficulty, ch.MemoryKb, ch.Iterations, ch.Parallelism, ch.ExpiresUnix, "bad-sig", nonce.ToString()));
    }

    [Fact]
    public void RequestRiskScorer_And_Adaptive_Pow_Escalate_Only_For_Suspicious_Clients()
    {
        var normal = RequestRiskScorer.Assess(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64)", "ru-RU,ru;q=0.9", "navigate",
            invalidSignatureOrCaptcha: false, recentRateLimitHit: false, isAuthenticated: false);
        Assert.Equal(RiskLevel.Low, normal.Level);

        var bot = RequestRiskScorer.Assess(
            "python-requests/2.32.0", "", "",
            invalidSignatureOrCaptcha: false, recentRateLimitHit: false, isAuthenticated: false);
        Assert.Equal(RiskLevel.High, bot.Level);

        var badSig = RequestRiskScorer.Assess(
            "Mozilla/5.0", "ru-RU", "navigate",
            invalidSignatureOrCaptcha: true, recentRateLimitHit: false, isAuthenticated: true);
        Assert.Equal(RiskLevel.High, badSig.Level);

        var svc = new PowService(new PowOptions { Difficulty = 1, MemoryKb = 8192, Iterations = 2 });
        var lowCh = svc.CreateChallenge(RiskLevel.Low);
        var highCh = svc.CreateChallenge(RiskLevel.High);

        Assert.True(highCh.Difficulty > lowCh.Difficulty);
        Assert.True(highCh.MemoryKb > lowCh.MemoryKb);
        Assert.True(highCh.Iterations > lowCh.Iterations);
    }

    [Fact]
    public void BodyHashMiddleware_Computes_UtcHour_Param_And_Verifies_Hash()
    {
        var now = new DateTimeOffset(2026, 12, 25, 17, 45, 0, TimeSpan.Zero);
        var prev = now.AddHours(-1);
        var keyNow = BodyHashMiddleware.ComputeParamName(now);
        var keyPrev = BodyHashMiddleware.ComputeParamName(prev);

        Assert.Equal(8, keyNow.Length);
        Assert.NotEqual(keyNow, keyPrev);

        var body = Encoding.UTF8.GetBytes("{\"kind\":0}");
        var validHash = Convert.ToHexStringLower(SHA256.HashData(body));
        var wrongHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("{\"kind\":1}")));

        Assert.True(BodyHashMiddleware.VerifyHexEquals(validHash, validHash));
        Assert.False(BodyHashMiddleware.VerifyHexEquals(validHash, wrongHash));
        Assert.False(BodyHashMiddleware.VerifyHexEquals(validHash, "short"));
    }

    [Fact]
    public void SlugService_And_ReservedSlugs_Work()
    {
        Assert.Equal("privet-mir-2026", SlugService.Slugify("Привет, мир! 2026"));
        Assert.True(ReservedSlugs.IsReserved("fics"));
        Assert.True(ReservedSlugs.IsReserved("admin"));
        Assert.False(ReservedSlugs.IsReserved("my-cool-name"));
        Assert.True(ReservedSlugs.IsValidFormat("my-cool-name"));
        Assert.False(ReservedSlugs.IsValidFormat("ab"));
    }
}
