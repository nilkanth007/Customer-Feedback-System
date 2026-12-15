using FluentValidation;

namespace BuildingBlocks.Common.Validation;

/// <summary>Reusable FluentValidation rules.</summary>
public static class ValidationRules
{
    /// <summary>Rejects values containing markup characters or control characters.</summary>
    public static IRuleBuilderOptions<T, string?> NoMarkup<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(value => value is null || (value.IndexOfAny(['<', '>']) < 0 && !value.Any(c => char.IsControl(c) && c is not '\n' and not '\r')))
            .WithMessage("'{PropertyName}' contains characters that are not allowed.");

    /// <summary>Strong password policy: 8-128 chars with upper, lower, digit and symbol.</summary>
    public static IRuleBuilderOptions<T, string> StrongPassword<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty()
            .MinimumLength(8).WithMessage("Password must be at least 8 characters long.")
            .MaximumLength(128)
            .Must(p => p is not null && p.Any(char.IsUpper)).WithMessage("Password must contain an uppercase letter.")
            .Must(p => p is not null && p.Any(char.IsLower)).WithMessage("Password must contain a lowercase letter.")
            .Must(p => p is not null && p.Any(char.IsDigit)).WithMessage("Password must contain a digit.")
            .Must(p => p is not null && p.Any(c => !char.IsLetterOrDigit(c))).WithMessage("Password must contain a special character.");
}
