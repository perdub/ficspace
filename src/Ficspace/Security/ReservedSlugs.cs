using System.Text.RegularExpressions;

namespace Ficspace.Security;

public static partial class ReservedSlugs
{
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "fics", "fic", "fanfics", "read", "fandoms", "fandom", "tags", "tag",
        "u", "user", "users", "profile", "studio", "account", "admin", "mod",
        "api", "media", "health", "rules", "terms", "privacy", "about", "help",
        "login", "logout", "register", "signup", "signin", "search", "static",
        "assets", "css", "js", "img", "images", "fonts", "favicon", "robots",
        "sitemap", "www", "mail", "support", "system", "ficspace", "error"
    };

    public static bool IsReserved(string slug) =>
        string.IsNullOrWhiteSpace(slug) || Reserved.Contains(slug.Trim().ToLowerInvariant());

    public static bool IsValidFormat(string slug) =>
        !string.IsNullOrWhiteSpace(slug) && SlugPattern().IsMatch(slug);

    [GeneratedRegex("^[a-z0-9](?:[a-z0-9-]{1,30}[a-z0-9])?$")]
    private static partial Regex SlugPattern();
}
