namespace BuildingBlocks.Common.Sanitization;

/// <summary>Normalizes and sanitizes free-text user input before it is persisted.</summary>
public interface IInputSanitizer
{
    /// <summary>
    /// Removes HTML/script markup, control characters and angle brackets, collapses whitespace
    /// and trims the value. Returns <c>null</c> for <c>null</c> input.
    /// </summary>
    string? Sanitize(string? input);
}
