namespace BuildingBlocks.Common.Exceptions;

/// <summary>
/// Stable error codes returned in the <c>errorCode</c> extension of every error response.
/// Clients can rely on these values instead of parsing messages.
/// </summary>
public static class ErrorCodes
{
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string NotFound = "NOT_FOUND";
    public const string Conflict = "CONFLICT";
    public const string ConcurrencyConflict = "CONCURRENCY_CONFLICT";
    public const string Unauthorized = "UNAUTHORIZED";
    public const string Forbidden = "FORBIDDEN";
    public const string BusinessRuleViolation = "BUSINESS_RULE_VIOLATION";
    public const string TooManyRequests = "TOO_MANY_REQUESTS";
    public const string InternalError = "INTERNAL_ERROR";
    public const string InvalidCredentials = "INVALID_CREDENTIALS";
    public const string AccountLocked = "ACCOUNT_LOCKED";
    public const string InvalidRefreshToken = "INVALID_REFRESH_TOKEN";
    public const string EmailAlreadyRegistered = "EMAIL_ALREADY_REGISTERED";
    public const string BadRequest = "BAD_REQUEST";
}
