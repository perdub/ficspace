using System.Net;
using System.Text.RegularExpressions;
using Ganss.Xss;
using Markdig;

namespace Ficspace.Services;

public interface IContentRenderer
{
    string Render(string rawInput, Func<int, string?>? resolveChapterUrl = null);
    string RenderComment(string rawText);
    int CountWords(string htmlOrText);
}

public sealed partial class ContentRenderer : IContentRenderer
{
    private readonly MarkdownPipeline _pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .DisableHtml()
        .Build();

    private readonly HtmlSanitizer _chapterSanitizer;
    private readonly HtmlSanitizer _commentSanitizer;

    public ContentRenderer()
    {
        _chapterSanitizer = BuildChapterSanitizer();
        _commentSanitizer = BuildCommentSanitizer();
    }

    public string Render(string rawInput, Func<int, string?>? resolveChapterUrl = null)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
            return string.Empty;

        // If editor sent HTML (Tiptap), sanitize directly; otherwise treat as Markdown
        var looksLikeHtml = rawInput.TrimStart().StartsWith('<');
        var replacements = new List<(string Token, string Html)>();

        string ProtectShortcodes(string source)
        {
            source = AudioShortcodeRegex().Replace(source, m =>
            {
                var url = m.Groups["url"].Value.Trim();
                if (!IsSafeMediaUrl(url))
                    return string.Empty;

                var title = WebUtility.HtmlEncode(m.Groups["title"].Value.Trim());
                var safeUrl = WebUtility.HtmlEncode(url);
                var caption = string.IsNullOrEmpty(title) ? "Аудио" : title;
                var token = $"FICSPACEAUDIO{replacements.Count}TOKEN";
                replacements.Add((token, $"<figure class=\"audio-embed\"><figcaption>{caption}</figcaption><audio controls preload=\"metadata\" src=\"{safeUrl}\"></audio></figure>"));
                return token;
            });

            source = ChapterRefRegex().Replace(source, m =>
            {
                if (!int.TryParse(m.Groups["id"].Value, out var chapterId))
                    return WebUtility.HtmlEncode(m.Value);

                var label = m.Groups["label"].Success && !string.IsNullOrWhiteSpace(m.Groups["label"].Value)
                    ? m.Groups["label"].Value.Trim()
                    : $"Глава #{chapterId}";

                var url = resolveChapterUrl?.Invoke(chapterId);
                var token = $"FICSPACECHREF{replacements.Count}TOKEN";
                var snippet = string.IsNullOrEmpty(url)
                    ? WebUtility.HtmlEncode(label)
                    : $"<a class=\"chapter-ref\" href=\"{WebUtility.HtmlEncode(url)}\">{WebUtility.HtmlEncode(label)}</a>";
                replacements.Add((token, snippet));
                return token;
            });

            return source;
        }

        var prepared = ProtectShortcodes(rawInput);
        var html = looksLikeHtml ? prepared : Markdown.ToHtml(prepared, _pipeline);

        foreach (var (token, snippet) in replacements)
            html = html.Replace(token, snippet, StringComparison.Ordinal);

        return _chapterSanitizer.Sanitize(html);
    }

    public string RenderComment(string rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
            return string.Empty;

        var html = Markdown.ToHtml(rawText, _pipeline);
        return _commentSanitizer.Sanitize(html);
    }

    public int CountWords(string htmlOrText)
    {
        if (string.IsNullOrWhiteSpace(htmlOrText))
            return 0;

        var stripped = HtmlTagRegex().Replace(htmlOrText, " ");
        var decoded = WebUtility.HtmlDecode(stripped);
        return WordRegex().Matches(decoded).Count;
    }

    private static bool IsSafeMediaUrl(string url) =>
        url.StartsWith("/media/", StringComparison.OrdinalIgnoreCase);

    private static HtmlSanitizer BuildChapterSanitizer()
    {
        var s = new HtmlSanitizer();
        s.AllowedTags.Clear();
        foreach (var tag in new[]
        {
            "p", "br", "hr", "h1", "h2", "h3", "h4", "strong", "b", "em", "i",
            "u", "s", "del", "mark", "blockquote", "ul", "ol", "li", "code", "pre",
            "table", "thead", "tbody", "tr", "th", "td", "a", "img", "figure",
            "figcaption", "audio", "source", "details", "summary", "span"
        })
            s.AllowedTags.Add(tag);

        s.AllowedAttributes.Clear();
        foreach (var attr in new[]
        {
            "href", "title", "alt", "src", "class", "controls", "preload",
            "type", "open", "data-chapter-id", "data-media-id"
        })
            s.AllowedAttributes.Add(attr);

        s.AllowedSchemes.Clear();
        s.AllowedSchemes.Add("http");
        s.AllowedSchemes.Add("https");

        s.AllowedCssProperties.Clear();
        return s;
    }

    private static HtmlSanitizer BuildCommentSanitizer()
    {
        var s = new HtmlSanitizer();
        s.AllowedTags.Clear();
        foreach (var tag in new[] { "p", "br", "strong", "b", "em", "i", "s", "del", "blockquote", "code", "a", "ul", "ol", "li" })
            s.AllowedTags.Add(tag);

        s.AllowedAttributes.Clear();
        s.AllowedAttributes.Add("href");
        s.AllowedAttributes.Add("title");

        s.AllowedSchemes.Clear();
        s.AllowedSchemes.Add("http");
        s.AllowedSchemes.Add("https");
        s.AllowedCssProperties.Clear();
        return s;
    }

    [GeneratedRegex(@"::audio\[(?<title>[^\]]*)\]\((?<url>[^)\s]+)\)")]
    private static partial Regex AudioShortcodeRegex();

    [GeneratedRegex(@"\[\[chapter:(?<id>\d+)(?:\|(?<label>[^\]]+))?\]\]")]
    private static partial Regex ChapterRefRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordRegex();
}
