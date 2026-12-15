using BuildingBlocks.Domain;

namespace Feedback.Domain;

/// <summary>
/// Database-configurable keyword rule used by the automatic categorizer.
/// Managers/admins can tune categorization without redeploying.
/// </summary>
public sealed class CategoryKeywordRule : Entity
{
    private CategoryKeywordRule()
    {
    }

    public FeedbackCategory Category { get; private set; }

    public string Keyword { get; private set; } = string.Empty;

    public int Weight { get; private set; } = 1;

    public bool IsActive { get; private set; } = true;

    public static CategoryKeywordRule Create(FeedbackCategory category, string keyword, int weight = 1)
    {
        if (string.IsNullOrWhiteSpace(keyword))
        {
            throw new DomainException("Keyword is required.");
        }

        if (weight is < 1 or > 10)
        {
            throw new DomainException("Weight must be between 1 and 10.");
        }

        return new CategoryKeywordRule { Category = category, Keyword = keyword.Trim().ToLowerInvariant(), Weight = weight };
    }
}
