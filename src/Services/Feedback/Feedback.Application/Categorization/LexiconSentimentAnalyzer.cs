using Feedback.Domain;

namespace Feedback.Application.Categorization;

public sealed record SentimentResult(Sentiment Sentiment, decimal Score);

/// <summary>Strategy for estimating customer sentiment.</summary>
public interface ISentimentAnalyzer
{
    SentimentResult Analyze(int rating, string? comment);
}

/// <summary>
/// Combines the star rating (60%) with a word-lexicon score of the comment (40%), handling
/// simple negations ("not good"). Scores &gt;= 0.25 are positive, &lt;= -0.25 negative.
/// </summary>
public sealed class LexiconSentimentAnalyzer : ISentimentAnalyzer
{
    internal const decimal PositiveThreshold = 0.25m;
    internal const decimal NegativeThreshold = -0.25m;
    private const decimal RatingWeight = 0.6m;
    private const decimal TextWeight = 0.4m;
    private const int NegationWindow = 2;

    private static readonly HashSet<string> PositiveWords = new(StringComparer.Ordinal)
    {
        "good", "great", "excellent", "friendly", "helpful", "clean", "fast", "quick", "love", "loved", "amazing", "nice",
        "fresh", "polite", "happy", "recommend", "perfect", "best", "satisfied", "easy", "wonderful", "pleasant",
        "affordable", "courteous", "tidy", "efficient", "fantastic", "awesome", "smooth", "spotless", "reasonable",
    };

    private static readonly HashSet<string> NegativeWords = new(StringComparer.Ordinal)
    {
        "bad", "poor", "rude", "dirty", "slow", "expensive", "terrible", "awful", "worst", "broken", "unhelpful",
        "stale", "rotten", "disappointed", "disappointing", "unfriendly", "overpriced", "messy", "crowded", "missing",
        "horrible", "waste", "smelly", "filthy", "damaged", "expired", "unavailable", "ignored", "annoying", "unacceptable",
        "frustrating", "long", "wrong",
    };

    private static readonly HashSet<string> Negators = new(StringComparer.Ordinal)
    {
        "not", "no", "never", "hardly", "barely", "without", "nothing",
    };

    public SentimentResult Analyze(int rating, string? comment)
    {
        var ratingScore = (Math.Clamp(rating, CustomerFeedback.MinRating, CustomerFeedback.MaxRating) - 3) / 2m;
        var textScore = ScoreText(TextTokenizer.Tokenize(comment));

        var score = textScore.HasValue
            ? (RatingWeight * ratingScore) + (TextWeight * textScore.Value)
            : ratingScore;
        score = decimal.Round(Math.Clamp(score, -1m, 1m), 3);

        var sentiment = score switch
        {
            >= PositiveThreshold => Sentiment.Positive,
            <= NegativeThreshold => Sentiment.Negative,
            _ => Sentiment.Neutral,
        };

        return new SentimentResult(sentiment, score);
    }

    private static int Polarity(string token)
    {
        if (PositiveWords.Contains(token))
        {
            return 1;
        }

        return NegativeWords.Contains(token) ? -1 : 0;
    }

    /// <summary>Returns a score in [-1, 1], or null when the text has no sentiment-bearing words.</summary>
    internal static decimal? ScoreText(IReadOnlyList<string> tokens)
    {
        int positive = 0, negative = 0, lastNegatorIndex = -NegationWindow - 1;

        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (Negators.Contains(token) || token.EndsWith("n't", StringComparison.Ordinal))
            {
                lastNegatorIndex = i;
                continue;
            }

            var polarity = Polarity(token);
            if (polarity == 0)
            {
                continue;
            }

            if (i - lastNegatorIndex <= NegationWindow)
            {
                polarity = -polarity;
            }

            if (polarity > 0)
            {
                positive++;
            }
            else
            {
                negative++;
            }
        }

        var total = positive + negative;
        return total == 0 ? null : (positive - negative) / (decimal)total;
    }
}
