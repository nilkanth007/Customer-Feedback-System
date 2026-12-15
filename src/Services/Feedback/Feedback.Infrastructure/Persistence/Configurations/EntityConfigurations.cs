using Feedback.Domain;
using Feedback.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Feedback.Infrastructure.Persistence.Configurations;

internal sealed class CustomerFeedbackConfiguration : IEntityTypeConfiguration<CustomerFeedback>
{
    public void Configure(EntityTypeBuilder<CustomerFeedback> builder)
    {
        builder.ToTable("Feedback");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.Comment).HasMaxLength(CustomerFeedback.MaxCommentLength);
        builder.Property(f => f.Category).HasConversion<string>().HasMaxLength(32).IsUnicode(false);
        builder.Property(f => f.CategorySource).HasConversion<string>().HasMaxLength(16).IsUnicode(false);
        builder.Property(f => f.Sentiment).HasConversion<string>().HasMaxLength(16).IsUnicode(false);
        builder.Property(f => f.Channel).HasConversion<string>().HasMaxLength(16).IsUnicode(false);
        builder.Property(f => f.SentimentScore).HasPrecision(4, 3);
        builder.Property(f => f.RowVersion).IsRowVersion();

        builder.HasOne(f => f.Store).WithMany().HasForeignKey(f => f.StoreId).OnDelete(DeleteBehavior.Restrict);
        builder.HasQueryFilter(f => !f.IsDeleted);

        // Covering indexes for the manager list (store + date), category filters and "my feedback".
        builder.HasIndex(f => new { f.StoreId, f.CreatedAtUtc })
            .IsDescending(false, true)
            .IncludeProperties(f => new { f.Rating, f.Category, f.Sentiment })
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("IX_Feedback_Store_CreatedAt");
        builder.HasIndex(f => new { f.Category, f.CreatedAtUtc })
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("IX_Feedback_Category_CreatedAt");
        builder.HasIndex(f => new { f.CustomerId, f.CreatedAtUtc })
            .IsDescending(false, true)
            .HasDatabaseName("IX_Feedback_Customer_CreatedAt");
        builder.HasIndex(f => f.CreatedAtUtc)
            .IsDescending()
            .IncludeProperties(f => new { f.StoreId, f.Rating, f.Sentiment })
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("IX_Feedback_CreatedAt");
    }
}

internal sealed class StoreConfiguration : IEntityTypeConfiguration<Store>
{
    public void Configure(EntityTypeBuilder<Store> builder)
    {
        builder.ToTable("Stores");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Code).HasMaxLength(16).IsUnicode(false).IsRequired();
        builder.Property(s => s.Name).HasMaxLength(100).IsRequired();
        builder.Property(s => s.City).HasMaxLength(100).IsRequired();
        builder.HasIndex(s => s.Code).IsUnique().HasDatabaseName("UX_Stores_Code");
    }
}

internal sealed class CategoryKeywordRuleConfiguration : IEntityTypeConfiguration<CategoryKeywordRule>
{
    public void Configure(EntityTypeBuilder<CategoryKeywordRule> builder)
    {
        builder.ToTable("CategoryKeywordRules");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Category).HasConversion<string>().HasMaxLength(32).IsUnicode(false);
        builder.Property(r => r.Keyword).HasMaxLength(64).IsRequired();
        builder.HasIndex(r => new { r.Category, r.Keyword }).IsUnique().HasDatabaseName("UX_CategoryKeywordRules_Category_Keyword");
    }
}

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.RoutingKey).HasMaxLength(128).IsUnicode(false).IsRequired();
        builder.Property(m => m.Payload).IsRequired();
        builder.Property(m => m.CorrelationId).HasMaxLength(64).IsUnicode(false);
        builder.Property(m => m.LastError).HasMaxLength(2000);

        // Small filtered index: only rows still waiting to be published.
        builder.HasIndex(m => m.OccurredAtUtc)
            .HasFilter("[ProcessedAtUtc] IS NULL")
            .HasDatabaseName("IX_OutboxMessages_Pending");
    }
}
