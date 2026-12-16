using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wigo.Migrations
{
    /// <inheritdoc />
    public partial class AddOcrLab : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OcrTestRuns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Mode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ModelKeys = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    SampleIds = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    TotalCalls = table.Column<int>(type: "int", nullable: false),
                    EstimatedCostUsd = table.Column<decimal>(type: "decimal(18,6)", nullable: false),
                    CostCapUsd = table.Column<decimal>(type: "decimal(18,6)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FinishedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OcrTestRuns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OcrTestSamples",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Label = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ExpectedAmount = table.Column<decimal>(type: "decimal(18,0)", nullable: true),
                    ExpectedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpectedMerchant = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ExpectedInvoiceNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    StoredFileName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OcrTestSamples", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OcrTestResults",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RunId = table.Column<int>(type: "int", nullable: false),
                    SampleId = table.Column<int>(type: "int", nullable: false),
                    ModelKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ModelId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    IsFallback = table.Column<bool>(type: "bit", nullable: false),
                    Message = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Merchant = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    TransactionDate = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    InvoiceNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    AmountConfidence = table.Column<int>(type: "int", nullable: false),
                    DateConfidence = table.Column<int>(type: "int", nullable: false),
                    MerchantConfidence = table.Column<int>(type: "int", nullable: false),
                    InvoiceConfidence = table.Column<int>(type: "int", nullable: false),
                    AmountCorrect = table.Column<bool>(type: "bit", nullable: true),
                    DateCorrect = table.Column<bool>(type: "bit", nullable: true),
                    MerchantCorrect = table.Column<bool>(type: "bit", nullable: true),
                    InvoiceCorrect = table.Column<bool>(type: "bit", nullable: true),
                    ElapsedMs = table.Column<long>(type: "bigint", nullable: false),
                    InputTokens = table.Column<int>(type: "int", nullable: true),
                    OutputTokens = table.Column<int>(type: "int", nullable: true),
                    CostUsd = table.Column<decimal>(type: "decimal(18,6)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OcrTestResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OcrTestResults_OcrTestRuns_RunId",
                        column: x => x.RunId,
                        principalTable: "OcrTestRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_OcrTestResults_OcrTestSamples_SampleId",
                        column: x => x.SampleId,
                        principalTable: "OcrTestSamples",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OcrTestResults_RunId_SampleId_ModelKey",
                table: "OcrTestResults",
                columns: new[] { "RunId", "SampleId", "ModelKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OcrTestResults_SampleId",
                table: "OcrTestResults",
                column: "SampleId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OcrTestResults");

            migrationBuilder.DropTable(
                name: "OcrTestRuns");

            migrationBuilder.DropTable(
                name: "OcrTestSamples");
        }
    }
}
