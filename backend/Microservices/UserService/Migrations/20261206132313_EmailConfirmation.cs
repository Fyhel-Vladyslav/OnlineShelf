using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UserService.Migrations
{
    /// <inheritdoc />
    public partial class EmailConfirmation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "EmailVerifySentAt",
                schema: "user_service",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EmailVerifyTokenExpiry",
                schema: "user_service",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EmailVerifyTokenHash",
                schema: "user_service",
                table: "Users",
                type: "text",
                nullable: true);

            // Наявні користувачі створені до введення підтвердження пошти (State = 0 за замовчуванням): без цього вони
            // втратили б доступ, щойно New стане обмеженим станом.
            migrationBuilder.Sql("UPDATE user_service.\"Users\" SET \"State\" = 1, \"EmailVerified\" = TRUE WHERE \"State\" = 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EmailVerifySentAt",
                schema: "user_service",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "EmailVerifyTokenExpiry",
                schema: "user_service",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "EmailVerifyTokenHash",
                schema: "user_service",
                table: "Users");
        }
    }
}
