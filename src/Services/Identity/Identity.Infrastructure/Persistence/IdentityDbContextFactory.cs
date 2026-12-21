using Identity.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Identity.Infrastructure.Persistence;

/// <summary>Used only by the <c>dotnet ef</c> tooling to create migrations.</summary>
internal sealed class IdentityDbContextFactory : IDesignTimeDbContextFactory<IdentityDbContext>
{
    public IdentityDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("CFS_DESIGN_CONNECTION")
            ?? "Server=localhost\\SQLEXPRESS;Database=CFS_Identity;Trusted_Connection=True;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "identity"))
            .Options;
        return new IdentityDbContext(options, new DataProtectionFieldEncryptor(new EphemeralDataProtectionProvider()));
    }
}
