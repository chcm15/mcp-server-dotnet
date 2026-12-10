using System.Net;
using System.Text.RegularExpressions;

namespace CommunityLibrary.McpServer;

public readonly record struct TrimmedText(string Text, bool Truncated);

/// <summary>
/// Shapes free text before it reaches the model: removes HTML (including script and style
/// blocks), decodes entities, collapses whitespace and cuts long fields.
/// </summary>
public static partial class TextTrimmer
{
    public const string Ellipsis = "…";

    public static string StripHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var text = ScriptOrStyleBlock().Replace(html, " ");
        text = BlockTag().Replace(text, " ");
        text = AnyTag().Replace(text, string.Empty);
        text = WebUtility.HtmlDecode(text);
        return Whitespace().Replace(text, " ").Trim();
    }

    /// <summary>Cuts the text to at most <paramref name="maxChars"/> characters, preferring a word boundary.</summary>
    public static TrimmedText Truncate(string text, int maxChars)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxChars, 2);
        if (text.Length <= maxChars)
        {
            return new TrimmedText(text, Truncated: false);
        }

        var cut = text[..(maxChars - Ellipsis.Length)];
        var lastSpace = cut.LastIndexOf(' ');
        if (lastSpace > cut.Length / 2)
        {
            cut = cut[..lastSpace];
        }

        return new TrimmedText(cut.TrimEnd(' ', ',', ';', ':', '.') + Ellipsis, Truncated: true);
    }

    public static TrimmedText Clean(string? html, int maxChars) => Truncate(StripHtml(html), maxChars);

    [GeneratedRegex(@"<(script|style)\b[^>]*>.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ScriptOrStyleBlock();

    [GeneratedRegex(@"</?(p|br|div|li|ul|ol|h[1-6]|tr|td|th|table|blockquote)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockTag();

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex AnyTag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
