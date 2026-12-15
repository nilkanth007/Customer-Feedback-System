using Feedback.Application.Abstractions;
using Feedback.Application.Categorization;
using Feedback.Domain;

namespace Feedback.UnitTests;

public class KeywordFeedbackCategorizerTests
{
    private static readonly IReadOnlyList<KeywordRule> Rules =
    [
        new(FeedbackCategory.StaffBehaviour, "staff", 3),
        new(FeedbackCategory.StaffBehaviour, "rude", 3),
        new(FeedbackCategory.Pricing, "price", 3),
        new(FeedbackCategory.Pricing, "value for money", 3),
        new(FeedbackCategory.CheckoutWaitTime, "queue", 3),
        new(FeedbackCategory.ProductAvailability, "out of stock", 4),
        new(FeedbackCategory.Cleanliness, "dirty", 3),
    ];

    private static KeywordFeedbackCategorizer Create()
    {
        var provider = new Mock<ICategoryRuleProvider>();
        provider.Setup(p => p.GetRulesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Rules);
        return new KeywordFeedbackCategorizer(provider.Object);
    }

    [Theory]
    [InlineData("The staff were rude to me", FeedbackCategory.StaffBehaviour)]
    [InlineData("Prices are too high", FeedbackCategory.Pricing)]
    [InlineData("Not good value for money", FeedbackCategory.Pricing)]
    [InlineData("Milk was out of stock again", FeedbackCategory.ProductAvailability)]
    [InlineData("The floor was DIRTY", FeedbackCategory.Cleanliness)]
    [InlineData("Lovely day", FeedbackCategory.Other)]
    public async Task Categorizes_by_weighted_keywords(string text, FeedbackCategory expected)
    {
        var result = await Create().CategorizeAsync(text, CancellationToken.None);

        Assert.Equal(expected, result.Category);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task Empty_text_is_other_with_zero_confidence(string? text)
    {
        var result = await Create().CategorizeAsync(text, CancellationToken.None);

        Assert.Equal(FeedbackCategory.Other, result.Category);
        Assert.Equal(0m, result.Confidence);
    }

    [Fact]
    public async Task Strongest_category_wins_and_confidence_reflects_share()
    {
        var result = await Create().CategorizeAsync("Rude staff and a long queue", CancellationToken.None);

        Assert.Equal(FeedbackCategory.StaffBehaviour, result.Category);
        Assert.Equal(0.67m, result.Confidence);
        Assert.Contains("rude", result.MatchedKeywords);
    }

    [Fact]
    public void Short_keywords_do_not_match_as_prefix()
    {
        var result = KeywordFeedbackCategorizer.Categorize(["lineup"], [new KeywordRule(FeedbackCategory.CheckoutWaitTime, "line", 1), new KeywordRule(FeedbackCategory.Pricing, "cost", 1)]);
        var shortKeyword = KeywordFeedbackCategorizer.Categorize(["offers"], [new KeywordRule(FeedbackCategory.Pricing, "off", 1)]);

        Assert.Equal(FeedbackCategory.CheckoutWaitTime, result.Category);
        Assert.Equal(FeedbackCategory.Other, shortKeyword.Category);
    }

    [Fact]
    public void Phrase_occurrences_are_counted()
    {
        var tokens = "out of stock and out of stock".Split(' ');

        var result = KeywordFeedbackCategorizer.Categorize(tokens, Rules);

        Assert.Equal(FeedbackCategory.ProductAvailability, result.Category);
        Assert.Equal(1m, result.Confidence);
    }
}

public class LexiconSentimentAnalyzerTests
{
    private readonly LexiconSentimentAnalyzer _analyzer = new();

    [Theory]
    [InlineData(5, null, Sentiment.Positive)]
    [InlineData(4, null, Sentiment.Positive)]
    [InlineData(3, null, Sentiment.Neutral)]
    [InlineData(2, null, Sentiment.Negative)]
    [InlineData(1, null, Sentiment.Negative)]
    [InlineData(5, "Excellent and friendly staff", Sentiment.Positive)]
    [InlineData(3, "Rude and slow, terrible", Sentiment.Negative)]
    [InlineData(3, "Great, clean and fast", Sentiment.Positive)]
    [InlineData(4, "The service was not good at all, awful", Sentiment.Neutral)]
    public void Combines_rating_and_text(int rating, string? comment, Sentiment expected) =>
        Assert.Equal(expected, _analyzer.Analyze(rating, comment).Sentiment);

    [Fact]
    public void Score_is_bounded()
    {
        Assert.Equal(1m, _analyzer.Analyze(5, "great amazing excellent").Score);
        Assert.Equal(-1m, _analyzer.Analyze(1, "awful terrible").Score);
    }

    [Theory]
    [InlineData("not good", -1)]
    [InlineData("wasn't bad", 1)]
    [InlineData("never rude", 1)]
    [InlineData("good", 1)]
    public void Negations_flip_polarity(string text, int expectedSign)
    {
        var score = LexiconSentimentAnalyzer.ScoreText(text.Split(' '));

        Assert.Equal(expectedSign, Math.Sign(score!.Value));
    }

    [Fact]
    public void Text_without_sentiment_words_has_no_score() =>
        Assert.Null(LexiconSentimentAnalyzer.ScoreText(["the", "store", "is", "open"]));
}
