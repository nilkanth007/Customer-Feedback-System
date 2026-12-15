using Identity.Domain;
using Identity.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Identity.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    private readonly IFieldEncryptor _encryptor;

    public UserConfiguration(IFieldEncryptor encryptor) => _encryptor = encryptor;

    public void Configure(EntityTypeBuilder<User> builder)
    {
        var encrypted = new ValueConverter<string, string>(v => _encryptor.Encrypt(v), v => _encryptor.Decrypt(v));

        builder.ToTable("Users");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();

        // Personal data: encrypted at rest (ciphertext is larger than the plain value).
        builder.Property(u => u.Email).HasConversion(encrypted).HasMaxLength(1024).IsRequired();
        builder.Property(u => u.FullName).HasConversion(encrypted).HasMaxLength(1024).IsRequired();

        builder.Property(u => u.EmailHash).HasMaxLength(64).IsUnicode(false).IsFixedLength().IsRequired();
        builder.Property(u => u.PasswordHash).HasMaxLength(256).IsUnicode(false).IsRequired();
        builder.Property(u => u.Role).HasMaxLength(32).IsUnicode(false).IsRequired();
        builder.Property(u => u.RowVersion).IsRowVersion();

        builder.HasIndex(u => u.EmailHash).IsUnique().HasDatabaseName("UX_Users_EmailHash");
        builder.HasIndex(u => new { u.Role, u.CreatedAtUtc }).HasDatabaseName("IX_Users_Role_CreatedAt");
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.TokenHash).HasMaxLength(64).IsUnicode(false).IsFixedLength().IsRequired();
        builder.Property(t => t.ReplacedByTokenHash).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.Property(t => t.RevocationReason).HasMaxLength(64);
        builder.Ignore(t => t.IsRevoked);

        builder.HasIndex(t => t.TokenHash).IsUnique().HasDatabaseName("UX_RefreshTokens_TokenHash");
        builder.HasIndex(t => new { t.UserId, t.ExpiresAtUtc })
            .HasFilter("[RevokedAtUtc] IS NULL")
            .HasDatabaseName("IX_RefreshTokens_User_Active");

        builder.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
