using Identity.Domain;
using Identity.Infrastructure.Persistence.Configurations;
using Identity.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence;

public sealed class IdentityDbContext : DbContext, IDataProtectionKeyContext
{
    private readonly IFieldEncryptor _encryptor;

    public IdentityDbContext(DbContextOptions<IdentityDbContext> options, IFieldEncryptor encryptor)
        : base(options)
    {
        _encryptor = encryptor;
    }

    public DbSet<User> Users => Set<User>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    /// <summary>Data Protection key ring (used for personal-data encryption).</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("identity");
        modelBuilder.ApplyConfiguration(new UserConfiguration(_encryptor));
        modelBuilder.ApplyConfiguration(new RefreshTokenConfiguration());
        modelBuilder.Entity<DataProtectionKey>().ToTable("DataProtectionKeys");
    }
}
