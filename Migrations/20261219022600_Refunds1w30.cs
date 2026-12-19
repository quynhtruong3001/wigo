using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wigo.Migrations
{
    /// <inheritdoc />
    public partial class Refunds1w30 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "NeedsRefund",
                table: "Expenses",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // Giao dịch người ngoài (1w1 đợt E) luôn cần hoàn tiền.
            migrationBuilder.Sql("UPDATE Expenses SET NeedsRefund = 1 WHERE SubmitLinkId IS NOT NULL");

            migrationBuilder.CreateTable(
                name: "ExpenseRefunds",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ExpenseId = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    PaidOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ProofUrl = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedByName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpenseRefunds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExpenseRefunds_Expenses_ExpenseId",
                        column: x => x.ExpenseId,
                        principalTable: "Expenses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.UpdateData(
                table: "Expenses",
                keyColumn: "Id",
                keyValue: 1,
                column: "NeedsRefund",
                value: false);

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseRefunds_ExpenseId",
                table: "ExpenseRefunds",
                column: "ExpenseId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExpenseRefunds");

            migrationBuilder.DropColumn(
                name: "NeedsRefund",
                table: "Expenses");
        }
    }
}
