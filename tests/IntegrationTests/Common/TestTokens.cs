using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace IntegrationTests.Common;

/// <summary>Mints access tokens exactly like the Identity service does, for testing other services in isolation.</summary>
public static class TestTokens
{
    public static string Create(string role, Guid? userId = null, string signingKey = "integration-test-signing-key-0123456789abcdef")
    {
        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "cfs-identity",
            Audience = "cfs-clients",
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(15),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)), SecurityAlgorithms.HmacSha256),
            Subject = new ClaimsIdentity(
            [
                new Claim("sub", (userId ?? Guid.NewGuid()).ToString()),
                new Claim("name", "Test User"),
                new Claim("role", role),
            ]),
        });
    }

    public static HttpClient WithToken(this HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
