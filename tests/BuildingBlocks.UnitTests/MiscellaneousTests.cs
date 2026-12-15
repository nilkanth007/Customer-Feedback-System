using System.Text.Json;
using BuildingBlocks.Common.Http;
using BuildingBlocks.Common.Logging;
using BuildingBlocks.Common.Pagination;
using BuildingBlocks.Common.Security;
using BuildingBlocks.Common.Validation;
using FluentValidation;

namespace BuildingBlocks.UnitTests;

public class MiscellaneousTests
{
    [Theory]
    [InlineData("john.doe@example.com", "jo***@example.com")]
    [InlineData("a@b.com", "a***@b.com")]
    [InlineData("invalid", "***")]
    [InlineData("", "")]
    public void MaskEmail_hides_local_part(string email, string expected) =>
        Assert.Equal(expected, SensitiveDataDestructuringPolicy.MaskEmail(email));

    [Theory]
    [InlineData("Password", true)]
    [InlineData("RefreshToken", true)]
    [InlineData("Email", true)]
    [InlineData("Rating", false)]
    public void Sensitive_property_names_are_detected(string name, bool expected) =>
        Assert.Equal(expected, SensitiveDataDestructuringPolicy.IsSensitive(name));

    [Fact]
    public void PagedResult_computes_paging_metadata()
    {
        var result = new PagedResult<int>([1, 2], Page: 2, PageSize: 2, TotalCount: 5);

        Assert.Equal(3, result.TotalPages);
        Assert.True(result.HasNextPage);
        Assert.True(result.HasPreviousPage);
        Assert.Equal(2, new PageRequest { Page = 2, PageSize = 2 }.Skip);
    }

    [Theory]
    [InlineData("Customer", true)]
    [InlineData("StoreManager", true)]
    [InlineData("Admin", true)]
    [InlineData("admin", false)]
    [InlineData(null, false)]
    public void Roles_IsValid(string? role, bool expected) => Assert.Equal(expected, Roles.IsValid(role));

    private sealed record PasswordModel(string Password);

    private sealed class PasswordValidator : AbstractValidator<PasswordModel>
    {
        public PasswordValidator() => RuleFor(x => x.Password).StrongPassword();
    }

    private sealed record TextModel(string? Text);

    private sealed class TextValidator : AbstractValidator<TextModel>
    {
        public TextValidator() => RuleFor(x => x.Text).NoMarkup();
    }

    [Theory]
    [InlineData("Str0ng!Pass", true)]
    [InlineData("weak", false)]
    [InlineData("alllowercase1!", false)]
    [InlineData("NoDigits!!", false)]
    [InlineData("NoSymbol123", false)]
    public void StrongPassword_rule(string password, bool valid) =>
        Assert.Equal(valid, new PasswordValidator().Validate(new PasswordModel(password)).IsValid);

    [Theory]
    [InlineData("hello", true)]
    [InlineData(null, true)]
    [InlineData("<script>", false)]
    public void NoMarkup_rule(string? text, bool valid) =>
        Assert.Equal(valid, new TextValidator().Validate(new TextModel(text)).IsValid);

    [Fact]
    public void UtcDateTimeJsonConverter_writes_unspecified_dates_as_utc()
    {
        var options = new JsonSerializerOptions { Converters = { new UtcDateTimeJsonConverter() } };
        var json = JsonSerializer.Serialize(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Unspecified), options);

        Assert.Equal("\"2026-01-02T03:04:05Z\"", json);
        Assert.Equal(DateTimeKind.Utc, JsonSerializer.Deserialize<DateTime>("\"2026-01-02T03:04:05\"", options).Kind);
    }
}
