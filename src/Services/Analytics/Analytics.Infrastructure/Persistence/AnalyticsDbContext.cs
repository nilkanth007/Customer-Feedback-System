using Analytics.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Analytics.Infrastructure.Persistence;

public sealed class AnalyticsDbContext : DbContext
{
    public AnalyticsDbContext(DbContextOptions<AnalyticsDbContext> options)
        : base(options)
    {
    }

    public DbSet<DailyStoreSummary> DailyStoreSummaries => Set<DailyStoreSummary>();

    public DbSet<DailyCategorySummary> DailyCategorySummaries => Set<DailyCategorySummary>();

    public DbSet<FeedbackSnapshot> FeedbackSnapshots => Set<FeedbackSnapshot>();

    public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("analytics");

        modelBuilder.Entity<DailyStoreSummary>(b =>
        {
            b.ToTable("DailyStoreSummaries");
            b.HasKey(s => s.Id);
            b.Property(s => s.Id).ValueGeneratedNever();
            b.Property(s => s.StoreName).HasMaxLength(100).IsRequired();
            b.HasIndex(s => new { s.StoreId, s.Date }).IsUnique().HasDatabaseName("UX_DailyStoreSummaries_Store_Date");
            b.HasIndex(s => s.Date).HasDatabaseName("IX_DailyStoreSummaries_Date");
        });

        modelBuilder.Entity<DailyCategorySummary>(b =>
        {
            b.ToTable("DailyCategorySummaries");
            b.HasKey(s => s.Id);
            b.Property(s => s.Id).ValueGeneratedNever();
            b.Property(s => s.Category).HasMaxLength(32).IsUnicode(false).IsRequired();
            b.HasIndex(s => new { s.StoreId, s.Date, s.Category }).IsUnique().HasDatabaseName("UX_DailyCategorySummaries_Store_Date_Category");
            b.HasIndex(s => new { s.Date, s.Category })
                .IncludeProperties(s => new { s.Count, s.RatingSum, s.NegativeCount })
                .HasDatabaseName("IX_DailyCategorySummaries_Date_Category");
        });

        modelBuilder.Entity<FeedbackSnapshot>(b =>
        {
            b.ToTable("FeedbackSnapshots");
            b.HasKey(s => s.Id);
            b.Property(s => s.Id).ValueGeneratedNever();
            b.Property(s => s.StoreName).HasMaxLength(100).IsRequired();
            b.Property(s => s.Category).HasMaxLength(32).IsUnicode(false).IsRequired();
            b.Property(s => s.Sentiment).HasMaxLength(16).IsUnicode(false).IsRequired();
            b.Property(s => s.SentimentScore).HasPrecision(4, 3);
            b.Property(s => s.CommentExcerpt).HasMaxLength(256);
            b.HasIndex(s => new { s.Sentiment, s.SubmittedAtUtc }).IsDescending(false, true).HasDatabaseName("IX_FeedbackSnapshots_Sentiment_SubmittedAt");
            b.HasIndex(s => new { s.StoreId, s.Sentiment, s.SubmittedAtUtc }).IsDescending(false, false, true).HasDatabaseName("IX_FeedbackSnapshots_Store_Sentiment_SubmittedAt");
        });

        modelBuilder.Entity<ProcessedEvent>(b =>
        {
            b.ToTable("ProcessedEvents");
            b.HasKey(e => e.EventId);
            b.Property(e => e.EventType).HasMaxLength(64).IsUnicode(false).IsRequired();
        });
    }
}

/// <summary>Used only by the <c>dotnet ef</c> tooling to create migrations.</summary>
internal sealed class AnalyticsDbContextFactory : IDesignTimeDbContextFactory<AnalyticsDbContext>
{
    public AnalyticsDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("CFS_DESIGN_CONNECTION")
            ?? "Server=localhost\\SQLEXPRESS;Database=CFS_Analytics;Trusted_Connection=True;TrustServerCertificate=True";
        return new AnalyticsDbContext(new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "analytics"))
            .Options);
    }
}
