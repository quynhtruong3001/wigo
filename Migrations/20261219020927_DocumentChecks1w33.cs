using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wigo.Migrations
{
    /// <inheritdoc />
    public partial class DocumentChecks1w33 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "DocEvidence",
                table: "ExpenseTransfers",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DocKind",
                table: "ExpenseTransfers",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "DocOther",
                table: "ExpenseTransfers",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "DocSuspicious",
                table: "ExpenseTransfers",
                type: "bit",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DocumentChecks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FileSha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ModelId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    POther = table.Column<double>(type: "float", nullable: false),
                    PEvidence = table.Column<double>(type: "float", nullable: false),
                    Suspicious = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentChecks", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentChecks_FileSha256_ModelId",
                table: "DocumentChecks",
                columns: new[] { "FileSha256", "ModelId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DocumentChecks");

            migrationBuilder.DropColumn(
                name: "DocEvidence",
                table: "ExpenseTransfers");

            migrationBuilder.DropColumn(
                name: "DocKind",
                table: "ExpenseTransfers");

            migrationBuilder.DropColumn(
                name: "DocOther",
                table: "ExpenseTransfers");

            migrationBuilder.DropColumn(
                name: "DocSuspicious",
                table: "ExpenseTransfers");
        }
    }
}
