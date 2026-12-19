using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wigo.Migrations
{
    /// <inheritdoc />
    public partial class DemoSeed1w36 : Migration
    {
        // 1w36: bỏ HasData (dự án / giao dịch / mã theo dõi mẫu) khỏi WigoDbContext. Các câu lệnh xóa / chèn dữ liệu mà EF sinh ra đã được XÓA
        // khỏi Up và Down một cách cố ý: production đang chứa dữ liệu thật gắn với các hàng seed cũ (Project 1, Expense 1, TrackingToken 1),
        // migration này chỉ được cập nhật snapshot, KHÔNG được xóa hay chèn dữ liệu.
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsDemo",
                table: "AspNetUsers",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "DemoUsageCounters",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Date = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AiCalls = table.Column<int>(type: "int", nullable: false),
                    Submissions = table.Column<int>(type: "int", nullable: false),
                    Files = table.Column<int>(type: "int", nullable: false),
                    Bytes = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DemoUsageCounters", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DemoUsageCounters_UserId_Date",
                table: "DemoUsageCounters",
                columns: new[] { "UserId", "Date" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DemoUsageCounters");

            migrationBuilder.DropColumn(
                name: "IsDemo",
                table: "AspNetUsers");
        }
    }
}
