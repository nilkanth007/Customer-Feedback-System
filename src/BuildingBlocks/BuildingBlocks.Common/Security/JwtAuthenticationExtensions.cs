using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace BuildingBlocks.Common.Security;

public static class JwtAuthenticationExtensions
{
    /// <summary>
    /// Registers JWT bearer authentication and the shared role-based authorization policies.
    /// </summary>
    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var jwt = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = CreateValidationParameters(jwt);
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.AnyAuthenticatedUser, p => p.RequireAuthenticatedUser())
            .AddPolicy(Policies.CustomerOnly, p => p.RequireRole(Roles.Customer))
            .AddPolicy(Policies.ManagerOrAdmin, p => p.RequireRole(Roles.StoreManager, Roles.Admin))
            .AddPolicy(Policies.AdminOnly, p => p.RequireRole(Roles.Admin));

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
        return services;
    }

    public static TokenValidationParameters CreateValidationParameters(JwtOptions jwt) => new()
    {
        ValidateIssuer = true,
        ValidIssuer = jwt.Issuer,
        ValidateAudience = true,
        ValidAudience = jwt.Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = CustomClaimTypes.Name,
        RoleClaimType = CustomClaimTypes.Role,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
    };
}
