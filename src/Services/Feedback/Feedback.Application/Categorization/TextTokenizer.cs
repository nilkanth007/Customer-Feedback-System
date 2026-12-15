using System.Text.RegularExpressions;

namespace Feedback.Application.Categorization;

internal static partial class TextTokenizer
{
    /// <summary>Splits text into lower-case word tokens (letters and apostrophes).</summary>
    public static IReadOnlyList<string> Tokenize(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? []
            : Words().Matches(text.ToLowerInvariant()).Select(m => m.Value.Trim('\'')).Where(w => w.Length > 0).ToList();

    [GeneratedRegex(@"[\p{L}']+", RegexOptions.None, matchTimeoutMilliseconds: 500)]
    private static partial Regex Words();
}
