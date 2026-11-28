using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalizationService.src.PersonalizationService.Repository.EfCore.Migrations
{
    /// <inheritdoc />
    public partial class AddProfileFeatures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ProfileApplied",
                schema: "personalization_service",
                table: "try_events",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ProfileApplied",
                schema: "personalization_service",
                table: "feedback_responses",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "profile_features",
                schema: "personalization_service",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    FeatureKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ChosenW = table.Column<double>(type: "double precision", nullable: false),
                    ExpectedW = table.Column<double>(type: "double precision", nullable: false),
                    RatingSum = table.Column<double>(type: "double precision", nullable: false),
                    RatingN = table.Column<double>(type: "double precision", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profile_features", x => new { x.UserId, x.FeatureKey });
                });

            migrationBuilder.CreateTable(
                name: "user_profiles",
                schema: "personalization_service",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RatingSum = table.Column<double>(type: "double precision", nullable: false),
                    RatingN = table.Column<double>(type: "double precision", nullable: false),
                    TryEventsCount = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_profiles", x => x.UserId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_try_events_UserId_ProfileApplied",
                schema: "personalization_service",
                table: "try_events",
                columns: new[] { "UserId", "ProfileApplied" });

            migrationBuilder.CreateIndex(
                name: "IX_feedback_responses_UserId_ProfileApplied",
                schema: "personalization_service",
                table: "feedback_responses",
                columns: new[] { "UserId", "ProfileApplied" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "profile_features",
                schema: "personalization_service");

            migrationBuilder.DropTable(
                name: "user_profiles",
                schema: "personalization_service");

            migrationBuilder.DropIndex(
                name: "IX_try_events_UserId_ProfileApplied",
                schema: "personalization_service",
                table: "try_events");

            migrationBuilder.DropIndex(
                name: "IX_feedback_responses_UserId_ProfileApplied",
                schema: "personalization_service",
                table: "feedback_responses");

            migrationBuilder.DropColumn(
                name: "ProfileApplied",
                schema: "personalization_service",
                table: "try_events");

            migrationBuilder.DropColumn(
                name: "ProfileApplied",
                schema: "personalization_service",
                table: "feedback_responses");
        }
    }
}
