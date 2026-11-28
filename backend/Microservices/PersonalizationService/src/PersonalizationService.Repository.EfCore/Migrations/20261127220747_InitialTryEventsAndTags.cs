using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalizationService.src.PersonalizationService.Repository.EfCore.Migrations
{
    /// <inheritdoc />
    public partial class InitialTryEventsAndTags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "personalization_service");

            migrationBuilder.CreateTable(
                name: "feedback_tags",
                schema: "personalization_service",
                columns: table => new
                {
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Category = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_feedback_tags", x => x.Code);
                });

            migrationBuilder.CreateTable(
                name: "try_events",
                schema: "personalization_service",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    GenerationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChosenOutfitKey = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ChosenPosition = table.Column<int>(type: "integer", nullable: false),
                    ScorerVersion = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Shown = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_try_events", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_try_events_UserId_CreatedAt",
                schema: "personalization_service",
                table: "try_events",
                columns: new[] { "UserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_try_events_UserId_GenerationId_ChosenOutfitKey",
                schema: "personalization_service",
                table: "try_events",
                columns: new[] { "UserId", "GenerationId", "ChosenOutfitKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "feedback_tags",
                schema: "personalization_service");

            migrationBuilder.DropTable(
                name: "try_events",
                schema: "personalization_service");
        }
    }
}
