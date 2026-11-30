using System.Net;
using System.Text.RegularExpressions;

namespace ChurchManagement.Api.Helpers;

// Turns the editor's HTML into plain text for search and the word count, and cleans up tags.
public static partial class NoteText
{
    public const int MaxTags = 10;
    public const int MaxTagLength = 30;

    [GeneratedRegex(@"</(p|div|li|h[1-6]|blockquote)>|<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockEnd();

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex AnyTag();

    [GeneratedRegex(@"[ \t\r\f\v]+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\s*\n\s*")]
    private static partial Regex Lines();

    public static string ToPlain(string html)
    {
        var withBreaks = BlockEnd().Replace(html, "\n");
        var text = WebUtility.HtmlDecode(AnyTag().Replace(withBreaks, " "));
        text = Spaces().Replace(text, " ");
        text = Lines().Replace(text, "\n");
        return text.Trim();
    }

    public static int CountWords(string plain) =>
        plain.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    // " Faith, GRACE ,faith" -> ["faith", "grace"]: trimmed, lower case, no commas, no repeats, clipped
    public static List<string> CleanTags(IEnumerable<string>? tags) =>
        (tags ?? [])
            .Select(t => string.Join(" ", t.Replace(",", " ").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant())
            .Select(t => t.Length > MaxTagLength ? t[..MaxTagLength].Trim() : t)
            .Where(t => t.Length > 0)
            .Distinct()
            .Take(MaxTags)
            .ToList();

    public static string PackTags(IEnumerable<string> tags)
    {
        var list = tags.ToList();
        return list.Count == 0 ? "," : "," + string.Join(',', list) + ",";
    }

    public static List<string> UnpackTags(string packed) =>
        packed.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
}
