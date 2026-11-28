using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalizationService.src.PersonalizationService.Repository.EfCore.Migrations
{
    /// <inheritdoc />
    public partial class AddFeedbackPrompts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "feedback_prompts",
                schema: "personalization_service",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    TryEventId = table.Column<Guid>(type: "uuid", nullable: false),
                    OutfitKey = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AskedCount = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ShownAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AnsweredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_feedback_prompts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_feedback_prompts_try_events_TryEventId",
                        column: x => x.TryEventId,
                        principalSchema: "personalization_service",
                        principalTable: "try_events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "prompt_schedule",
                schema: "personalization_service",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    NextAllowedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DismissStreak = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_prompt_schedule", x => x.UserId);
                });

            migrationBuilder.CreateTable(
                name: "feedback_responses",
                schema: "personalization_service",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PromptId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Rating = table.Column<int>(type: "integer", nullable: false),
                    AnsweredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_feedback_responses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_feedback_responses_feedback_prompts_PromptId",
                        column: x => x.PromptId,
                        principalSchema: "personalization_service",
                        principalTable: "feedback_prompts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "feedback_response_tags",
                schema: "personalization_service",
                columns: table => new
                {
                    ResponseId = table.Column<Guid>(type: "uuid", nullable: false),
                    TagCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_feedback_response_tags", x => new { x.ResponseId, x.TagCode });
                    table.ForeignKey(
                        name: "FK_feedback_response_tags_feedback_responses_ResponseId",
                        column: x => x.ResponseId,
                        principalSchema: "personalization_service",
                        principalTable: "feedback_responses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_feedback_response_tags_feedback_tags_TagCode",
                        column: x => x.TagCode,
                        principalSchema: "personalization_service",
                        principalTable: "feedback_tags",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_feedback_prompts_TryEventId",
                schema: "personalization_service",
                table: "feedback_prompts",
                column: "TryEventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_feedback_prompts_UserId_OutfitKey",
                schema: "personalization_service",
                table: "feedback_prompts",
                columns: new[] { "UserId", "OutfitKey" });

            migrationBuilder.CreateIndex(
                name: "IX_feedback_prompts_UserId_Status",
                schema: "personalization_service",
                table: "feedback_prompts",
                columns: new[] { "UserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_feedback_response_tags_TagCode",
                schema: "personalization_service",
                table: "feedback_response_tags",
                column: "TagCode");

            migrationBuilder.CreateIndex(
                name: "IX_feedback_responses_PromptId",
                schema: "personalization_service",
                table: "feedback_responses",
                column: "PromptId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_feedback_responses_UserId_AnsweredAt",
                schema: "personalization_service",
                table: "feedback_responses",
                columns: new[] { "UserId", "AnsweredAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "feedback_response_tags",
                schema: "personalization_service");

            migrationBuilder.DropTable(
                name: "prompt_schedule",
                schema: "personalization_service");

            migrationBuilder.DropTable(
                name: "feedback_responses",
                schema: "personalization_service");

            migrationBuilder.DropTable(
                name: "feedback_prompts",
                schema: "personalization_service");
        }
    }
}
