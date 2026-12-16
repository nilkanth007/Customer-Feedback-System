using Feedback.Application.Abstractions;
using Feedback.Domain;

namespace Feedback.Application.Categorization;

public sealed record CategorizationResult(FeedbackCategory Category, decimal Confidence, IReadOnlyList<string> MatchedKeywords);

/// <summary>Strategy for assigning a business category to feedback text.</summary>
public interface IFeedbackCategorizer
{
    Task<CategorizationResult> CategorizeAsync(string? text, CancellationToken cancellationToken);
}

/// <summary>
/// Weighted keyword matching against rules stored in the database (cached in memory).
/// Single words match whole tokens or, for keywords of 4+ letters, token prefixes
/// (so "price" matches "prices"/"pricing"); multi-word keywords match as phrases.
/// </summary>
public sealed class KeywordFeedbackCategorizer : IFeedbackCategorizer
{
    private const int MinPrefixLength = 4;
    private readonly ICategoryRuleProvider _rules;

    public KeywordFeedbackCategorizer(ICategoryRuleProvider rules) => _rules = rules;

    public async Task<CategorizationResult> CategorizeAsync(string? text, CancellationToken cancellationToken)
    {
        var tokens = TextTokenizer.Tokenize(text);
        if (tokens.Count == 0)
        {
            return new CategorizationResult(FeedbackCategory.Other, 0m, []);
        }

        var rules = await _rules.GetRulesAsync(cancellationToken);
        return Categorize(tokens, rules);
    }

    internal static CategorizationResult Categorize(IReadOnlyList<string> tokens, IReadOnlyList<KeywordRule> rules)
    {
        var normalizedText = $" {string.Join(' ', tokens)} ";
        var scores = new Dictionary<FeedbackCategory, int>();
        var matched = new List<string>();

        foreach (var rule in rules)
        {
            var occurrences = CountOccurrences(rule.Keyword, tokens, normalizedText);
            if (occurrences == 0)
            {
                continue;
            }

            scores[rule.Category] = scores.GetValueOrDefault(rule.Category) + (occurrences * rule.Weight);
            matched.Add(rule.Keyword);
        }

        if (scores.Count == 0)
        {
            return new CategorizationResult(FeedbackCategory.Other, 0m, []);
        }

        var best = scores.OrderByDescending(s => s.Value).ThenBy(s => s.Key).First();
        var confidence = decimal.Round(best.Value / (decimal)scores.Values.Sum(), 2);
        return new CategorizationResult(best.Key, confidence, matched.Distinct().ToList());
    }

    private static int CountOccurrences(string keyword, IReadOnlyList<string> tokens, string normalizedText)
    {
        if (keyword.Contains(' ', StringComparison.Ordinal))
        {
            var phrase = $" {keyword} ";
            var count = 0;
            for (var index = normalizedText.IndexOf(phrase, StringComparison.Ordinal);
                 index >= 0;
                 index = normalizedText.IndexOf(phrase, index + 1, StringComparison.Ordinal))
            {
                count++;
            }

            return count;
        }

        return tokens.Count(token =>
            token == keyword || (keyword.Length >= MinPrefixLength && token.StartsWith(keyword, StringComparison.Ordinal)));
    }
}
