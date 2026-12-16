using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wigo.Migrations
{
    /// <inheritdoc />
    public partial class AddExpenseDiscount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ExpectedDiscount",
                table: "OcrTestSamples",
                type: "decimal(18,0)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountAmount",
                table: "OcrTestResults",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "DiscountCorrect",
                table: "OcrTestResults",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscountNote",
                table: "OcrTestResults",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ItemsJson",
                table: "OcrTestResults",
                type: "nvarchar(MAX)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Subtotal",
                table: "OcrTestResults",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountAmount",
                table: "Expenses",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscountNote",
                table: "Expenses",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Subtotal",
                table: "Expenses",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "Expenses",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "DiscountAmount", "DiscountNote", "Subtotal" },
                values: new object[] { null, null, null });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExpectedDiscount",
                table: "OcrTestSamples");

            migrationBuilder.DropColumn(
                name: "DiscountAmount",
                table: "OcrTestResults");

            migrationBuilder.DropColumn(
                name: "DiscountCorrect",
                table: "OcrTestResults");

            migrationBuilder.DropColumn(
                name: "DiscountNote",
                table: "OcrTestResults");

            migrationBuilder.DropColumn(
                name: "ItemsJson",
                table: "OcrTestResults");

            migrationBuilder.DropColumn(
                name: "Subtotal",
                table: "OcrTestResults");

            migrationBuilder.DropColumn(
                name: "DiscountAmount",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "DiscountNote",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "Subtotal",
                table: "Expenses");
        }
    }
}
