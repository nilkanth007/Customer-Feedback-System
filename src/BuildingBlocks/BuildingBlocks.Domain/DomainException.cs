namespace BuildingBlocks.Domain;

/// <summary>
/// Raised when a domain invariant or business rule is violated.
/// Mapped to HTTP 422 (Unprocessable Entity) by the global exception handler.
/// </summary>
public class DomainException : Exception
{
    public DomainException()
    {
    }

    public DomainException(string message) : base(message)
    {
    }

    public DomainException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
