using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wigo.Migrations
{
    /// <inheritdoc />
    public partial class PortalRedaction1w31 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PortalHiddenSections",
                table: "Projects",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PublicToken",
                table: "Projects",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsPublic",
                table: "Expenses",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "EvidenceRedactions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ExpenseId = table.Column<int>(type: "int", nullable: false),
                    SourceUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    RedactedUrls = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    PageCount = table.Column<int>(type: "int", nullable: false),
                    UpdatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    UpdatedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EvidenceRedactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EvidenceRedactions_Expenses_ExpenseId",
                        column: x => x.ExpenseId,
                        principalTable: "Expenses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.UpdateData(
                table: "Expenses",
                keyColumn: "Id",
                keyValue: 1,
                column: "IsPublic",
                value: false);

            migrationBuilder.UpdateData(
                table: "Projects",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "PortalHiddenSections", "PublicEnabled", "PublicToken" },
                values: new object[] { null, false, null });

            migrationBuilder.Sql("UPDATE Projects SET PublicEnabled = 0;");
            migrationBuilder.Sql("UPDATE Projects SET PublicToken = LOWER(REPLACE(CONVERT(varchar(36), NEWID()), '-', '')) WHERE PublicToken IS NULL;");
            migrationBuilder.Sql("UPDATE Expenses SET IsPublic = 1 WHERE Status = 3;");

            migrationBuilder.CreateIndex(
                name: "IX_Projects_PublicToken",
                table: "Projects",
                column: "PublicToken",
                unique: true,
                filter: "[PublicToken] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EvidenceRedactions_ExpenseId_SourceUrl",
                table: "EvidenceRedactions",
                columns: new[] { "ExpenseId", "SourceUrl" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EvidenceRedactions_Status",
                table: "EvidenceRedactions",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EvidenceRedactions");

            migrationBuilder.DropIndex(
                name: "IX_Projects_PublicToken",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "PortalHiddenSections",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "PublicToken",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "IsPublic",
                table: "Expenses");

            migrationBuilder.UpdateData(
                table: "Projects",
                keyColumn: "Id",
                keyValue: 1,
                column: "PublicEnabled",
                value: true);
        }
    }
}
