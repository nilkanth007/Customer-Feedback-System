using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;

namespace BuildingBlocks.Common.Exceptions;

/// <summary>
/// Base class for expected application errors that map to a specific HTTP status code
/// and a stable, machine-readable error code.
/// </summary>
public abstract class AppException : Exception
{
    protected AppException(string message, string errorCode, int statusCode, Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
        StatusCode = statusCode;
    }

    public string ErrorCode { get; }

    public int StatusCode { get; }

    public virtual string Title => ReasonPhrases.GetReasonPhrase(StatusCode);
}

public sealed class NotFoundException : AppException
{
    public NotFoundException(string resource, object key)
        : base($"{resource} '{key}' was not found.", ErrorCodes.NotFound, StatusCodes.Status404NotFound)
    {
    }
}

public sealed class ConflictException : AppException
{
    public ConflictException(string message, string errorCode = ErrorCodes.Conflict)
        : base(message, errorCode, StatusCodes.Status409Conflict)
    {
    }
}

public sealed class UnauthorizedException : AppException
{
    public UnauthorizedException(string message, string errorCode = ErrorCodes.Unauthorized)
        : base(message, errorCode, StatusCodes.Status401Unauthorized)
    {
    }
}

public sealed class ForbiddenException : AppException
{
    public ForbiddenException(string message = "You do not have permission to perform this action.")
        : base(message, ErrorCodes.Forbidden, StatusCodes.Status403Forbidden)
    {
    }
}

public sealed class TooManyRequestsException : AppException
{
    public TooManyRequestsException(string message, string errorCode = ErrorCodes.TooManyRequests)
        : base(message, errorCode, StatusCodes.Status429TooManyRequests)
    {
    }
}

/// <summary>
/// Raised when request data fails validation. Carries field-level error messages.
/// </summary>
public sealed class RequestValidationException : AppException
{
    public RequestValidationException(IDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.", ErrorCodes.ValidationFailed, StatusCodes.Status400BadRequest)
    {
        Errors = new Dictionary<string, string[]>(errors, StringComparer.OrdinalIgnoreCase);
    }

    public RequestValidationException(string field, string message)
        : this(new Dictionary<string, string[]> { [field] = [message] })
    {
    }

    public IReadOnlyDictionary<string, string[]> Errors { get; }
}
