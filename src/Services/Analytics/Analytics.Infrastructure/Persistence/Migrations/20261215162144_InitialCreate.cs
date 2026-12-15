using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Analytics.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "analytics");

            migrationBuilder.CreateTable(
                name: "DailyCategorySummaries",
                schema: "analytics",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Category = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Count = table.Column<int>(type: "int", nullable: false),
                    RatingSum = table.Column<int>(type: "int", nullable: false),
                    NegativeCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DailyCategorySummaries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DailyStoreSummaries",
                schema: "analytics",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    TotalCount = table.Column<int>(type: "int", nullable: false),
                    RatingSum = table.Column<int>(type: "int", nullable: false),
                    Rating1Count = table.Column<int>(type: "int", nullable: false),
                    Rating2Count = table.Column<int>(type: "int", nullable: false),
                    Rating3Count = table.Column<int>(type: "int", nullable: false),
                    Rating4Count = table.Column<int>(type: "int", nullable: false),
                    Rating5Count = table.Column<int>(type: "int", nullable: false),
                    PositiveCount = table.Column<int>(type: "int", nullable: false),
                    NeutralCount = table.Column<int>(type: "int", nullable: false),
                    NegativeCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DailyStoreSummaries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FeedbackSnapshots",
                schema: "analytics",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Rating = table.Column<int>(type: "int", nullable: false),
                    Category = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Sentiment = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    SentimentScore = table.Column<decimal>(type: "decimal(4,3)", precision: 4, scale: 3, nullable: false),
                    CommentExcerpt = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeedbackSnapshots", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProcessedEvents",
                schema: "analytics",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventType = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    ProcessedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProcessedEvents", x => x.EventId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DailyCategorySummaries_Date_Category",
                schema: "analytics",
                table: "DailyCategorySummaries",
                columns: new[] { "Date", "Category" })
                .Annotation("SqlServer:Include", new[] { "Count", "RatingSum", "NegativeCount" });

            migrationBuilder.CreateIndex(
                name: "UX_DailyCategorySummaries_Store_Date_Category",
                schema: "analytics",
                table: "DailyCategorySummaries",
                columns: new[] { "StoreId", "Date", "Category" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DailyStoreSummaries_Date",
                schema: "analytics",
                table: "DailyStoreSummaries",
                column: "Date");

            migrationBuilder.CreateIndex(
                name: "UX_DailyStoreSummaries_Store_Date",
                schema: "analytics",
                table: "DailyStoreSummaries",
                columns: new[] { "StoreId", "Date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FeedbackSnapshots_Sentiment_SubmittedAt",
                schema: "analytics",
                table: "FeedbackSnapshots",
                columns: new[] { "Sentiment", "SubmittedAtUtc" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_FeedbackSnapshots_Store_Sentiment_SubmittedAt",
                schema: "analytics",
                table: "FeedbackSnapshots",
                columns: new[] { "StoreId", "Sentiment", "SubmittedAtUtc" },
                descending: new[] { false, false, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DailyCategorySummaries",
                schema: "analytics");

            migrationBuilder.DropTable(
                name: "DailyStoreSummaries",
                schema: "analytics");

            migrationBuilder.DropTable(
                name: "FeedbackSnapshots",
                schema: "analytics");

            migrationBuilder.DropTable(
                name: "ProcessedEvents",
                schema: "analytics");
        }
    }
}
