using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Feedback.Infrastructure.Persistence;

/// <summary>Used only by the <c>dotnet ef</c> tooling to create migrations.</summary>
internal sealed class FeedbackDbContextFactory : IDesignTimeDbContextFactory<FeedbackDbContext>
{
    public FeedbackDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("CFS_DESIGN_CONNECTION")
            ?? "Server=localhost,1433;Database=CFS_Feedback;Integrated Security=false;TrustServerCertificate=True";
        return new FeedbackDbContext(new DbContextOptionsBuilder<FeedbackDbContext>()
            .UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "feedback"))
            .Options);
    }
}
