using Identity.Application.Contracts;
using Identity.Application.Validators;

namespace Identity.UnitTests;

public class ValidatorTests
{
    [Fact]
    public void Valid_registration_passes() =>
        Assert.True(new RegisterRequestValidator().Validate(new RegisterRequest("Jane O'Neil-Smith", "jane@example.com", "Secret@123", "Secret@123")).IsValid);

    [Theory]
    [InlineData("J", "jane@example.com", "Secret@123", "Secret@123", "FullName")]
    [InlineData("<script>", "jane@example.com", "Secret@123", "Secret@123", "FullName")]
    [InlineData("Jane", "not-an-email", "Secret@123", "Secret@123", "Email")]
    [InlineData("Jane", "jane@example.com", "short", "short", "Password")]
    [InlineData("Jane", "jane@example.com", "Secret@123", "Other@123", "ConfirmPassword")]
    public void Invalid_registration_reports_field(string name, string email, string password, string confirm, string field)
    {
        var result = new RegisterRequestValidator().Validate(new RegisterRequest(name, email, password, confirm));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == field);
    }

    [Fact]
    public void Login_requires_email_and_password()
    {
        var result = new LoginRequestValidator().Validate(new LoginRequest("", ""));

        Assert.Contains(result.Errors, e => e.PropertyName == "Email");
        Assert.Contains(result.Errors, e => e.PropertyName == "Password");
    }

    [Fact]
    public void Refresh_requires_token() =>
        Assert.False(new RefreshTokenRequestValidator().Validate(new RefreshTokenRequest("")).IsValid);

    [Theory]
    [InlineData("StoreManager", true)]
    [InlineData("SuperUser", false)]
    public void ChangeRole_accepts_known_roles_only(string role, bool valid) =>
        Assert.Equal(valid, new ChangeRoleRequestValidator().Validate(new ChangeRoleRequest(role)).IsValid);
}
