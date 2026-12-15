using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Ganss.Xss;

namespace BuildingBlocks.Common.Sanitization;

/// <summary>
/// Plain-text sanitizer backed by <see cref="HtmlSanitizer"/> with an empty allow-list,
/// so every tag and attribute is stripped while the text content is kept.
/// </summary>
public sealed partial class HtmlInputSanitizer : IInputSanitizer
{
    private readonly HtmlSanitizer _sanitizer;

    public HtmlInputSanitizer()
    {
        _sanitizer = new HtmlSanitizer();
        _sanitizer.AllowedTags.Clear();
        _sanitizer.AllowedAttributes.Clear();
        _sanitizer.AllowedCssProperties.Clear();
        _sanitizer.AllowedSchemes.Clear();
        _sanitizer.KeepChildNodes = true;

        // Keep the text of formatting tags (<b>, <i>...) but drop executable/style content entirely.
        _sanitizer.RemovingTag += (_, e) =>
        {
            if (e.Tag.NodeName is "SCRIPT" or "STYLE" or "IFRAME" or "OBJECT" or "NOSCRIPT" or "TEMPLATE")
            {
                e.Tag.InnerHtml = string.Empty;
            }
        };
    }

    public string? Sanitize(string? input)
    {
        if (input is null)
        {
            return null;
        }

        var withoutMarkup = WebUtility.HtmlDecode(_sanitizer.Sanitize(input));
        var builder = new StringBuilder(withoutMarkup.Length);
        foreach (var ch in withoutMarkup)
        {
            if (ch is '<' or '>')
            {
                continue;
            }

            builder.Append(char.IsControl(ch) && ch is not '\n' ? ' ' : ch);
        }

        return Whitespace().Replace(builder.ToString(), " ").Trim();
    }

    [GeneratedRegex(@"[ \t\r\f\v]{2,}", RegexOptions.None, matchTimeoutMilliseconds: 200)]
    private static partial Regex Whitespace();
}
