using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Serilog.Core;
using Serilog.Events;

namespace BuildingBlocks.Common.Logging;

/// <summary>
/// Masks properties that look like secrets or personal data (passwords, tokens, emails...)
/// whenever an object is destructured into a log event with the <c>@</c> operator.
/// </summary>
public sealed class SensitiveDataDestructuringPolicy : IDestructuringPolicy
{
    private const string Mask = "***";

    private static readonly string[] SensitiveNameFragments =
    [
        "password", "token", "secret", "key", "email", "phone", "authorization", "connectionstring",
    ];

    public bool TryDestructure(object value, ILogEventPropertyValueFactory propertyValueFactory, [NotNullWhen(true)] out LogEventPropertyValue? result)
    {
        var type = value.GetType();
        if (type.IsPrimitive || type.IsEnum || value is string || value is DateTime || value is Guid || value is decimal ||
            type.Namespace?.StartsWith("System", StringComparison.Ordinal) == true)
        {
            result = null;
            return false;
        }

        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
            .Select(p => new LogEventProperty(
                p.Name,
                IsSensitive(p.Name)
                    ? new ScalarValue(Mask)
                    : propertyValueFactory.CreatePropertyValue(p.GetValue(value), destructureObjects: true)));

        result = new StructureValue(properties, type.Name);
        return true;
    }

    internal static bool IsSensitive(string propertyName) =>
        SensitiveNameFragments.Any(fragment => propertyName.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    /// <summary>Masks an email address for logging, e.g. <c>jo***@example.com</c>.</summary>
    public static string MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return string.Empty;
        }

        var at = email.IndexOf('@', StringComparison.Ordinal);
        return at <= 0 ? Mask : string.Concat(email.AsSpan(0, Math.Min(2, at)), Mask, email.AsSpan(at));
    }
}
