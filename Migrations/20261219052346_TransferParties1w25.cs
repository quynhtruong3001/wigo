using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wigo.Migrations
{
    /// <inheritdoc />
    public partial class TransferParties1w25 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReceiverAccount",
                table: "ExpenseTransfers",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceiverBank",
                table: "ExpenseTransfers",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceiverName",
                table: "ExpenseTransfers",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SenderAccount",
                table: "ExpenseTransfers",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SenderBank",
                table: "ExpenseTransfers",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SenderName",
                table: "ExpenseTransfers",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReceiverAccount",
                table: "ExpenseTransfers");

            migrationBuilder.DropColumn(
                name: "ReceiverBank",
                table: "ExpenseTransfers");

            migrationBuilder.DropColumn(
                name: "ReceiverName",
                table: "ExpenseTransfers");

            migrationBuilder.DropColumn(
                name: "SenderAccount",
                table: "ExpenseTransfers");

            migrationBuilder.DropColumn(
                name: "SenderBank",
                table: "ExpenseTransfers");

            migrationBuilder.DropColumn(
                name: "SenderName",
                table: "ExpenseTransfers");
        }
    }
}
