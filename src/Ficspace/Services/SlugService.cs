using System.Text;
using System.Text.RegularExpressions;

namespace Ficspace.Services;

public static partial class SlugService
{
    private static readonly Dictionary<char, string> CyrillicMap = new()
    {
        ['а'] = "a", ['б'] = "b", ['в'] = "v", ['г'] = "g", ['д'] = "d",
        ['е'] = "e", ['ё'] = "yo", ['ж'] = "zh", ['з'] = "z", ['и'] = "i",
        ['й'] = "y", ['к'] = "k", ['л'] = "l", ['м'] = "m", ['н'] = "n",
        ['о'] = "o", ['п'] = "p", ['р'] = "r", ['с'] = "s", ['т'] = "t",
        ['у'] = "u", ['ф'] = "f", ['х'] = "h", ['ц'] = "ts", ['ч'] = "ch",
        ['ш'] = "sh", ['щ'] = "sch", ['ъ'] = "", ['ы'] = "y", ['ь'] = "",
        ['э'] = "e", ['ю'] = "yu", ['я'] = "ya"
    };

    public static string Slugify(string input, int maxLength = 80)
    {
        if (string.IsNullOrWhiteSpace(input))
            return "item";

        var sb = new StringBuilder(input.Length);
        foreach (var ch in input.Trim().ToLowerInvariant())
        {
            if (CyrillicMap.TryGetValue(ch, out var mapped))
                sb.Append(mapped);
            else if (ch is >= 'a' and <= 'z' or >= '0' and <= '9')
                sb.Append(ch);
            else
                sb.Append('-');
        }

        var normalized = MultipleHyphens().Replace(sb.ToString(), "-").Trim('-');
        if (normalized.Length > maxLength)
            normalized = normalized[..maxLength].Trim('-');

        return string.IsNullOrEmpty(normalized) ? "item" : normalized;
    }

    [GeneratedRegex("-{2,}")]
    private static partial Regex MultipleHyphens();
}
