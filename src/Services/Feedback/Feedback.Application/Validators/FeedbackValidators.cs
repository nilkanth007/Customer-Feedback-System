using BuildingBlocks.Common.Pagination;
using BuildingBlocks.Common.Validation;
using Feedback.Application.Contracts;
using Feedback.Domain;
using FluentValidation;

namespace Feedback.Application.Validators;

public sealed class SubmitFeedbackRequestValidator : AbstractValidator<SubmitFeedbackRequest>
{
    public const int LowRatingThreshold = 2;
    public const int MinLowRatingCommentLength = 10;
    public const int MaxVisitAgeDays = 90;

    public SubmitFeedbackRequestValidator(TimeProvider clock)
    {
        RuleFor(x => x.StoreId).NotEmpty();

        RuleFor(x => x.Rating)
            .InclusiveBetween(CustomerFeedback.MinRating, CustomerFeedback.MaxRating);

        RuleFor(x => x.Comment)
            .MaximumLength(CustomerFeedback.MaxCommentLength)
            .Must(c => c is null || !c.Any(ch => char.IsControl(ch) && ch is not '\n' and not '\r' and not '\t'))
            .WithMessage("Comment contains invalid characters.");

        RuleFor(x => x.Comment)
            .NotEmpty().WithMessage("Please tell us what went wrong (a comment is required for ratings of 2 or less).")
            .MinimumLength(MinLowRatingCommentLength)
            .When(x => x.Rating <= LowRatingThreshold);

        RuleFor(x => x.Channel).IsInEnum();
        RuleFor(x => x.CategoryHint).IsInEnum().When(x => x.CategoryHint.HasValue);

        RuleFor(x => x.VisitDate)
            .Must(d => d!.Value <= DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(1))
            .WithMessage("Visit date cannot be in the future.")
            .Must(d => d!.Value >= DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(-MaxVisitAgeDays))
            .WithMessage($"Visit date cannot be more than {MaxVisitAgeDays} days ago.")
            .When(x => x.VisitDate.HasValue);
    }
}

public sealed class RecategorizeFeedbackRequestValidator : AbstractValidator<RecategorizeFeedbackRequest>
{
    public RecategorizeFeedbackRequestValidator()
    {
        RuleFor(x => x.Category).IsInEnum();
    }
}

public sealed class FeedbackListQueryValidator : AbstractValidator<FeedbackListQuery>
{
    private static readonly string[] SortFields = ["createdAt", "rating"];
    private static readonly string[] SortDirections = ["asc", "desc"];

    public FeedbackListQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, PageRequest.MaxPageSize);
        RuleFor(x => x.Category).IsInEnum().When(x => x.Category.HasValue);
        RuleFor(x => x.Sentiment).IsInEnum().When(x => x.Sentiment.HasValue);
        RuleFor(x => x.MinRating).InclusiveBetween(CustomerFeedback.MinRating, CustomerFeedback.MaxRating).When(x => x.MinRating.HasValue);
        RuleFor(x => x.MaxRating).InclusiveBetween(CustomerFeedback.MinRating, CustomerFeedback.MaxRating).When(x => x.MaxRating.HasValue);
        RuleFor(x => x)
            .Must(x => x.MinRating <= x.MaxRating).WithMessage("MinRating cannot be greater than MaxRating.")
            .When(x => x.MinRating.HasValue && x.MaxRating.HasValue);
        RuleFor(x => x)
            .Must(x => x.FromUtc <= x.ToUtc).WithMessage("FromUtc must be earlier than ToUtc.")
            .When(x => x.FromUtc.HasValue && x.ToUtc.HasValue);
        RuleFor(x => x.Search).MaximumLength(100).NoMarkup();
        RuleFor(x => x.SortBy).Must(s => SortFields.Contains(s, StringComparer.OrdinalIgnoreCase))
            .WithMessage($"SortBy must be one of: {string.Join(", ", SortFields)}.");
        RuleFor(x => x.SortDirection).Must(s => SortDirections.Contains(s, StringComparer.OrdinalIgnoreCase))
            .WithMessage("SortDirection must be 'asc' or 'desc'.");
    }
}
