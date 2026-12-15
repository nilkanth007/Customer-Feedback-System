using Analytics.Application.Contracts;
using FluentValidation;

namespace Analytics.Application.Validators;

public sealed class AnalyticsFilterValidator : AbstractValidator<AnalyticsFilter>
{
    public const int MaxRangeDays = 366;

    public AnalyticsFilterValidator()
    {
        RuleFor(x => x)
            .Must(x => x.From <= x.To).WithMessage("'From' must be on or before 'To'.")
            .When(x => x.From.HasValue && x.To.HasValue);
        RuleFor(x => x)
            .Must(x => x.To!.Value.DayNumber - x.From!.Value.DayNumber < MaxRangeDays)
            .WithMessage($"The date range cannot exceed {MaxRangeDays} days.")
            .When(x => x.From.HasValue && x.To.HasValue && x.From <= x.To);
        RuleFor(x => x.StoreId).NotEqual(Guid.Empty).When(x => x.StoreId.HasValue);
    }
}

public sealed class TrendFilterValidator : AbstractValidator<TrendFilter>
{
    public TrendFilterValidator()
    {
        Include(new AnalyticsFilterValidator());
        RuleFor(x => x.Granularity).IsInEnum();
    }
}
