using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Feedback.Infrastructure.Persistence;

/// <summary>Used only by the <c>dotnet ef</c> tooling to create migrations.</summary>
internal sealed class FeedbackDbContextFactory : IDesignTimeDbContextFactory<FeedbackDbContext>
{
    public FeedbackDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("CFS_DESIGN_CONNECTION")
            ?? "Server=localhost\\SQLEXPRESS;Database=CFS_Feedback;Trusted_Connection=True;TrustServerCertificate=True";
        return new FeedbackDbContext(new DbContextOptionsBuilder<FeedbackDbContext>()
            .UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "feedback"))
            .Options);
    }
}
