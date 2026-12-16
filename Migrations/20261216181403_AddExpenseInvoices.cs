using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wigo.Migrations
{
    /// <inheritdoc />
    public partial class AddExpenseInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Expenses_ProjectId",
                table: "Expenses");

            migrationBuilder.AddColumn<DateTime>(
                name: "DateFrom",
                table: "Expenses",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DateTo",
                table: "Expenses",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ExpenseInvoices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ExpenseId = table.Column<int>(type: "int", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    FileUrl = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    FileSha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: true),
                    Vendor = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    TaxCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    InvoiceSymbol = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    InvoiceNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    InvoiceDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ItemsJson = table.Column<string>(type: "nvarchar(MAX)", nullable: true),
                    Subtotal = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    DiscountAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    DiscountNote = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    OcrData = table.Column<string>(type: "nvarchar(MAX)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpenseInvoices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExpenseInvoices_Expenses_ExpenseId",
                        column: x => x.ExpenseId,
                        principalTable: "Expenses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ExpenseTransfers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ExpenseId = table.Column<int>(type: "int", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    FileUrl = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    FileSha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    TransferDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    OcrModelKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpenseTransfers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExpenseTransfers_Expenses_ExpenseId",
                        column: x => x.ExpenseId,
                        principalTable: "Expenses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.UpdateData(
                table: "Expenses",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "DateFrom", "DateTo" },
                values: new object[] { null, null });

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_ProjectId_DateTo",
                table: "Expenses",
                columns: new[] { "ProjectId", "DateTo" });

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseInvoices_ExpenseId_SortOrder",
                table: "ExpenseInvoices",
                columns: new[] { "ExpenseId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseTransfers_ExpenseId_SortOrder",
                table: "ExpenseTransfers",
                columns: new[] { "ExpenseId", "SortOrder" });

            // Chuyển dữ liệu cũ: mỗi giao dịch có chứng từ/thông tin hóa đơn thành 1 hóa đơn (chưa gắn tệp,
            // vì không biết tệp cũ thuộc hóa đơn nào; tệp cũ vẫn nằm ở Expenses.EvidenceUrls).
            migrationBuilder.Sql(@"
INSERT INTO ExpenseInvoices (ExpenseId, SortOrder, FileUrl, FileSha256, FileName, Vendor, TaxCode, InvoiceSymbol,
    InvoiceNumber, InvoiceDate, ItemsJson, Subtotal, DiscountAmount, DiscountNote, Amount, OcrData)
SELECT Id, 0, NULL, NULL, NULL, Vendor, NULL, NULL,
    InvoiceNumber, TransactionDate, ItemsJson, Subtotal, DiscountAmount, DiscountNote, ABS(Amount), OcrData
FROM Expenses
WHERE NOT (NoEvidence = 1 AND (EvidenceUrls IS NULL OR EvidenceUrls = ''));");

            // Ngày đầu/cuối: ngày trên chứng từ, thiếu thì lấy ngày nộp đổi sang giờ Việt Nam (UTC+7, không có giờ mùa hè, như WigoUi.ToLocal).
            migrationBuilder.Sql(@"
UPDATE Expenses SET DateFrom = COALESCE(TransactionDate, DATEADD(HOUR, 7, CreatedDate)),
                    DateTo = COALESCE(TransactionDate, DATEADD(HOUR, 7, CreatedDate));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExpenseInvoices");

            migrationBuilder.DropTable(
                name: "ExpenseTransfers");

            migrationBuilder.DropIndex(
                name: "IX_Expenses_ProjectId_DateTo",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "DateFrom",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "DateTo",
                table: "Expenses");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_ProjectId",
                table: "Expenses",
                column: "ProjectId");
        }
    }
}
