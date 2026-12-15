using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Feedback.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "feedback");

            migrationBuilder.CreateTable(
                name: "CategoryKeywordRules",
                schema: "feedback",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Category = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Keyword = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Weight = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CategoryKeywordRules", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OutboxMessages",
                schema: "feedback",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RoutingKey = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    Payload = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CorrelationId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ProcessedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    LastError = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboxMessages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Stores",
                schema: "feedback",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    City = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stores", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Feedback",
                schema: "feedback",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Rating = table.Column<int>(type: "int", nullable: false),
                    Comment = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Channel = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    VisitDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Category = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    CategorySource = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    Sentiment = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    SentimentScore = table.Column<decimal>(type: "decimal(4,3)", precision: 4, scale: 3, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Feedback", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Feedback_Stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "feedback",
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "UX_CategoryKeywordRules_Category_Keyword",
                schema: "feedback",
                table: "CategoryKeywordRules",
                columns: new[] { "Category", "Keyword" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Feedback_Category_CreatedAt",
                schema: "feedback",
                table: "Feedback",
                columns: new[] { "Category", "CreatedAtUtc" },
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Feedback_CreatedAt",
                schema: "feedback",
                table: "Feedback",
                column: "CreatedAtUtc",
                descending: new bool[0],
                filter: "[IsDeleted] = 0")
                .Annotation("SqlServer:Include", new[] { "StoreId", "Rating", "Sentiment" });

            migrationBuilder.CreateIndex(
                name: "IX_Feedback_Customer_CreatedAt",
                schema: "feedback",
                table: "Feedback",
                columns: new[] { "CustomerId", "CreatedAtUtc" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_Feedback_Store_CreatedAt",
                schema: "feedback",
                table: "Feedback",
                columns: new[] { "StoreId", "CreatedAtUtc" },
                descending: new[] { false, true },
                filter: "[IsDeleted] = 0")
                .Annotation("SqlServer:Include", new[] { "Rating", "Category", "Sentiment" });

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_Pending",
                schema: "feedback",
                table: "OutboxMessages",
                column: "OccurredAtUtc",
                filter: "[ProcessedAtUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Stores_Code",
                schema: "feedback",
                table: "Stores",
                column: "Code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CategoryKeywordRules",
                schema: "feedback");

            migrationBuilder.DropTable(
                name: "Feedback",
                schema: "feedback");

            migrationBuilder.DropTable(
                name: "OutboxMessages",
                schema: "feedback");

            migrationBuilder.DropTable(
                name: "Stores",
                schema: "feedback");
        }
    }
}
