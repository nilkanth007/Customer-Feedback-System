using BuildingBlocks.Common.Security;
using Identity.Domain;

namespace Identity.UnitTests;

internal static class TestData
{
    public static readonly DateTime Now = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);

    public static User Customer(string email = "jane@example.com", string hash = "HASH") =>
        User.Register("Jane Doe", email, hash, "PWD_HASH", Roles.Customer, Now);

    public static JwtOptions Jwt() => new()
    {
        Issuer = "test-issuer",
        Audience = "test-audience",
        SigningKey = "unit-test-signing-key-0123456789abcdefghij",
        AccessTokenMinutes = 15,
        RefreshTokenDays = 7,
    };
}
