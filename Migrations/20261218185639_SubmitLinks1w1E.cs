using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wigo.Migrations
{
    /// <inheritdoc />
    public partial class SubmitLinks1w1E : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RefundAccountName",
                table: "Expenses",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefundAccountNumber",
                table: "Expenses",
                type: "nvarchar(25)",
                maxLength: 25,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefundBankBin",
                table: "Expenses",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefundBankName",
                table: "Expenses",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefundQrUrl",
                table: "Expenses",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SubmitLinkId",
                table: "Expenses",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubmitterPhone",
                table: "Expenses",
                type: "nvarchar(15)",
                maxLength: 15,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ProjectSubmitLinks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProjectId = table.Column<int>(type: "int", nullable: false),
                    Token = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Label = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    MaxSubmissions = table.Column<int>(type: "int", nullable: true),
                    MaxPerPhone = table.Column<int>(type: "int", nullable: true),
                    MaxAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    AllowedCategoryIdsJson = table.Column<string>(type: "nvarchar(MAX)", nullable: true),
                    UseCount = table.Column<int>(type: "int", nullable: false),
                    RevokedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectSubmitLinks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProjectSubmitLinks_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.UpdateData(
                table: "Expenses",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "RefundAccountName", "RefundAccountNumber", "RefundBankBin", "RefundBankName", "RefundQrUrl", "SubmitLinkId", "SubmitterPhone" },
                values: new object[] { null, null, null, null, null, null, null });

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_SubmitLinkId_SubmitterPhone",
                table: "Expenses",
                columns: new[] { "SubmitLinkId", "SubmitterPhone" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectSubmitLinks_ProjectId",
                table: "ProjectSubmitLinks",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectSubmitLinks_Token",
                table: "ProjectSubmitLinks",
                column: "Token",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Expenses_ProjectSubmitLinks_SubmitLinkId",
                table: "Expenses",
                column: "SubmitLinkId",
                principalTable: "ProjectSubmitLinks",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Expenses_ProjectSubmitLinks_SubmitLinkId",
                table: "Expenses");

            migrationBuilder.DropTable(
                name: "ProjectSubmitLinks");

            migrationBuilder.DropIndex(
                name: "IX_Expenses_SubmitLinkId_SubmitterPhone",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "RefundAccountName",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "RefundAccountNumber",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "RefundBankBin",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "RefundBankName",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "RefundQrUrl",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "SubmitLinkId",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "SubmitterPhone",
                table: "Expenses");
        }
    }
}
