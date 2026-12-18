using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wigo.Migrations
{
    /// <inheritdoc />
    public partial class DropInvoiceDiscountColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1w29 đợt 3: trước khi bỏ cột, hóa đơn còn giảm giá kiểu cũ mà chưa có dòng điều chỉnh thì ghi thành MỘT dòng giảm giá
            // (cùng dạng JSON với InvoiceMath.SerializeAdjustments: camelCase, số tiền có dấu).
            migrationBuilder.Sql(@"
UPDATE ExpenseInvoices
SET AdjustmentsJson = N'[{""kind"":""discount"",""label"":""'
    + STRING_ESCAPE(COALESCE(NULLIF(LTRIM(RTRIM(DiscountNote)), N''), N'Giảm giá'), 'json')
    + N'"",""amount"":-' + CONVERT(nvarchar(30), CAST(ROUND(DiscountAmount, 0) AS decimal(18,0))) + N'}]'
WHERE DiscountAmount > 0 AND (AdjustmentsJson IS NULL OR LTRIM(RTRIM(AdjustmentsJson)) = N'');");

            migrationBuilder.DropColumn(
                name: "DiscountAmount",
                table: "ExpenseInvoices");

            migrationBuilder.DropColumn(
                name: "DiscountNote",
                table: "ExpenseInvoices");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DiscountAmount",
                table: "ExpenseInvoices",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscountNote",
                table: "ExpenseInvoices",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }
    }
}
