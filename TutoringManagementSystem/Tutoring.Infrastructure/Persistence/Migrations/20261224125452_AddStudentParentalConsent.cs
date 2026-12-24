using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tutoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentParentalConsent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AgeDeclaredAtUtc",
                table: "UserAccounts",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Is16OrOlder",
                table: "UserAccounts",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ParentEmail",
                table: "UserAccounts",
                type: "nvarchar(320)",
                maxLength: 320,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ParentalConsent",
                table: "UserAccounts",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "NotRequired");

            migrationBuilder.AddColumn<string>(
                name: "ParentalConsentVersion",
                table: "UserAccounts",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ParentalDecisionAtUtc",
                table: "UserAccounts",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ParentalConsentRequests",
                columns: table => new
                {
                    UserAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DecisionTokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UsedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParentalConsentRequests", x => x.UserAccountId);
                    table.ForeignKey(
                        name: "FK_ParentalConsentRequests_UserAccounts_UserAccountId",
                        column: x => x.UserAccountId,
                        principalTable: "UserAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ParentalConsentRequests_DecisionTokenHash",
                table: "ParentalConsentRequests",
                column: "DecisionTokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ParentalConsentRequests");

            migrationBuilder.DropColumn(
                name: "AgeDeclaredAtUtc",
                table: "UserAccounts");

            migrationBuilder.DropColumn(
                name: "Is16OrOlder",
                table: "UserAccounts");

            migrationBuilder.DropColumn(
                name: "ParentEmail",
                table: "UserAccounts");

            migrationBuilder.DropColumn(
                name: "ParentalConsent",
                table: "UserAccounts");

            migrationBuilder.DropColumn(
                name: "ParentalConsentVersion",
                table: "UserAccounts");

            migrationBuilder.DropColumn(
                name: "ParentalDecisionAtUtc",
                table: "UserAccounts");
        }
    }
}
