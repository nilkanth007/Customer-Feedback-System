using Feedback.Domain;
using Feedback.Infrastructure.Outbox;
using Feedback.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace Feedback.Infrastructure.Persistence;

public sealed class FeedbackDbContext : DbContext
{
    public FeedbackDbContext(DbContextOptions<FeedbackDbContext> options)
        : base(options)
    {
    }

    public DbSet<CustomerFeedback> Feedback => Set<CustomerFeedback>();

    public DbSet<Store> Stores => Set<Store>();

    public DbSet<CategoryKeywordRule> CategoryKeywordRules => Set<CategoryKeywordRule>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("feedback");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FeedbackDbContext).Assembly);
    }
}
