using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wigo.Migrations
{
    /// <inheritdoc />
    public partial class GeneralInvoiceAdjustments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AdjustmentsJson",
                table: "ExpenseInvoices",
                type: "nvarchar(MAX)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AmountEditReason",
                table: "ExpenseInvoices",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            // Dữ liệu cũ: mỗi hóa đơn có giảm giá kiểu cũ thành một dòng điều chỉnh loại "discount" (số tiền âm).
            // STRING_ESCAPE chống ký tự đặc biệt trong ghi chú; CONVERT decimal → chuỗi luôn dùng dấu chấm thập phân.
            migrationBuilder.Sql(@"
UPDATE [ExpenseInvoices]
SET [AdjustmentsJson] = N'[{""kind"":""discount"",""label"":""'
    + STRING_ESCAPE(COALESCE(NULLIF(LTRIM(RTRIM([DiscountNote])), N''), N'Giảm giá'), 'json')
    + N'"",""amount"":-' + CONVERT(nvarchar(40), [DiscountAmount]) + N'}]'
WHERE [DiscountAmount] > 0 AND [AdjustmentsJson] IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AdjustmentsJson",
                table: "ExpenseInvoices");

            migrationBuilder.DropColumn(
                name: "AmountEditReason",
                table: "ExpenseInvoices");
        }
    }
}
