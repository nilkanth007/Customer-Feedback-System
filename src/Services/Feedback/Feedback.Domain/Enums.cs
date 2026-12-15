namespace Feedback.Domain;

/// <summary>Business categories feedback is classified into.</summary>
public enum FeedbackCategory
{
    Other = 0,
    ProductQuality = 1,
    StaffBehaviour = 2,
    Cleanliness = 3,
    Pricing = 4,
    CheckoutWaitTime = 5,
    ProductAvailability = 6,
}

public enum Sentiment
{
    Negative = 0,
    Neutral = 1,
    Positive = 2,
}

/// <summary>Where the customer experience happened.</summary>
public enum FeedbackChannel
{
    InStore = 0,
    Online = 1,
    MobileApp = 2,
    Phone = 3,
}

/// <summary>Whether the category was assigned automatically or overridden by a manager.</summary>
public enum CategorySource
{
    Automatic = 0,
    Manual = 1,
}
