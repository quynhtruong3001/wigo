using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wigo.Migrations
{
    /// <inheritdoc />
    public partial class OcrLabStandardSamples : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExpectedAdjustmentsJson",
                table: "OcrTestSamples",
                type: "nvarchar(MAX)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExpectedItemsJson",
                table: "OcrTestSamples",
                type: "nvarchar(MAX)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExpectedSubtotal",
                table: "OcrTestSamples",
                type: "decimal(18,0)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StandardKey",
                table: "OcrTestSamples",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AdjustmentsCorrect",
                table: "OcrTestResults",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AdjustmentsExpected",
                table: "OcrTestResults",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AdjustmentsExtra",
                table: "OcrTestResults",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AdjustmentsJson",
                table: "OcrTestResults",
                type: "nvarchar(MAX)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AdjustmentsMatched",
                table: "OcrTestResults",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ItemsCorrect",
                table: "OcrTestResults",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ItemsExpected",
                table: "OcrTestResults",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ItemsExtra",
                table: "OcrTestResults",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ItemsMatched",
                table: "OcrTestResults",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SubtotalCorrect",
                table: "OcrTestResults",
                type: "bit",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExpectedAdjustmentsJson",
                table: "OcrTestSamples");

            migrationBuilder.DropColumn(
                name: "ExpectedItemsJson",
                table: "OcrTestSamples");

            migrationBuilder.DropColumn(
                name: "ExpectedSubtotal",
                table: "OcrTestSamples");

            migrationBuilder.DropColumn(
                name: "StandardKey",
                table: "OcrTestSamples");

            migrationBuilder.DropColumn(
                name: "AdjustmentsCorrect",
                table: "OcrTestResults");

            migrationBuilder.DropColumn(
                name: "AdjustmentsExpected",
                table: "OcrTestResults");

            migrationBuilder.DropColumn(
                name: "AdjustmentsExtra",
                table: "OcrTestResults");

            migrationBuilder.DropColumn(
                name: "AdjustmentsJson",
                table: "OcrTestResults");

            migrationBuilder.DropColumn(
                name: "AdjustmentsMatched",
                table: "OcrTestResults");

            migrationBuilder.DropColumn(
                name: "ItemsCorrect",
                table: "OcrTestResults");

            migrationBuilder.DropColumn(
                name: "ItemsExpected",
                table: "OcrTestResults");

            migrationBuilder.DropColumn(
                name: "ItemsExtra",
                table: "OcrTestResults");

            migrationBuilder.DropColumn(
                name: "ItemsMatched",
                table: "OcrTestResults");

            migrationBuilder.DropColumn(
                name: "SubtotalCorrect",
                table: "OcrTestResults");
        }
    }
}
