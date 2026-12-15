using BuildingBlocks.Domain;
using Feedback.Domain;

namespace Feedback.UnitTests;

public class CustomerFeedbackTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);

    private static CustomerFeedback Valid(int rating = 4, string? comment = "Nice", DateOnly? visit = null) =>
        CustomerFeedback.Submit(Guid.NewGuid(), Guid.NewGuid(), rating, comment, FeedbackChannel.InStore, visit, FeedbackCategory.Other, Sentiment.Positive, 0.5m, Now);

    [Fact]
    public void Submit_creates_feedback_with_automatic_category()
    {
        var feedback = Valid();

        Assert.Equal(CategorySource.Automatic, feedback.CategorySource);
        Assert.Equal(Now, feedback.CreatedAtUtc);
        Assert.False(feedback.IsDeleted);
    }

    [Fact]
    public void Blank_comment_is_stored_as_null() => Assert.Null(Valid(comment: "   ").Comment);

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void Rating_out_of_range_is_rejected(int rating) => Assert.Throws<DomainException>(() => Valid(rating));

    [Fact]
    public void Future_visit_date_is_rejected() =>
        Assert.Throws<DomainException>(() => Valid(visit: DateOnly.FromDateTime(Now).AddDays(5)));

    [Fact]
    public void Too_long_comment_is_rejected() =>
        Assert.Throws<DomainException>(() => Valid(comment: new string('a', CustomerFeedback.MaxCommentLength + 1)));

    [Fact]
    public void Missing_ids_and_invalid_score_are_rejected()
    {
        Assert.Throws<DomainException>(() => CustomerFeedback.Submit(Guid.Empty, Guid.NewGuid(), 3, null, FeedbackChannel.Online, null, FeedbackCategory.Other, Sentiment.Neutral, 0, Now));
        Assert.Throws<DomainException>(() => CustomerFeedback.Submit(Guid.NewGuid(), Guid.Empty, 3, null, FeedbackChannel.Online, null, FeedbackCategory.Other, Sentiment.Neutral, 0, Now));
        Assert.Throws<DomainException>(() => CustomerFeedback.Submit(Guid.NewGuid(), Guid.NewGuid(), 3, null, FeedbackChannel.Online, null, FeedbackCategory.Other, Sentiment.Neutral, 2, Now));
    }

    [Fact]
    public void Recategorize_marks_manual_and_returns_previous()
    {
        var feedback = Valid();

        var previous = feedback.Recategorize(FeedbackCategory.Pricing, Now.AddHours(1));

        Assert.Equal(FeedbackCategory.Other, previous);
        Assert.Equal(FeedbackCategory.Pricing, feedback.Category);
        Assert.Equal(CategorySource.Manual, feedback.CategorySource);
        Assert.Equal(Now.AddHours(1), feedback.UpdatedAtUtc);
        Assert.Throws<DomainException>(() => feedback.Recategorize((FeedbackCategory)99, Now));
    }

    [Fact]
    public void SoftDelete_flags_entity()
    {
        var feedback = Valid();
        feedback.SoftDelete(Now);
        Assert.True(feedback.IsDeleted);
    }

    [Fact]
    public void Store_and_rule_factories_validate_input()
    {
        var store = Store.Create(" str-9 ", " Name ", " City ");
        Assert.Equal("STR-9", store.Code);
        store.Deactivate();
        Assert.False(store.IsActive);
        Assert.Throws<DomainException>(() => Store.Create("", "x", "y"));

        var rule = CategoryKeywordRule.Create(FeedbackCategory.Pricing, " PRICE ", 2);
        Assert.Equal("price", rule.Keyword);
        Assert.Throws<DomainException>(() => CategoryKeywordRule.Create(FeedbackCategory.Pricing, " "));
        Assert.Throws<DomainException>(() => CategoryKeywordRule.Create(FeedbackCategory.Pricing, "x", 11));
    }
}
