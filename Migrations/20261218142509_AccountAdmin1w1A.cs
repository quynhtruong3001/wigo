using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wigo.Migrations
{
    /// <inheritdoc />
    public partial class AccountAdmin1w1A : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "MustChangePassword",
                table: "AspNetUsers",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // 1w1: bỏ quy tắc "FinanceLead là owner của dự án chưa có thành viên". Mỗi dự án chưa có dòng ProjectMembers nào được gán
            // một owner: người tạo (CreatedByUserId) nếu tài khoản còn tồn tại, nếu không thì lead@wigo.vn, nếu không có nữa thì bỏ qua
            // (chỉ Admin thấy). Email viết thường để khớp ProjectAccessService.
            migrationBuilder.Sql(@"
INSERT INTO ProjectMembers (ProjectId, Email, DisplayName, Role, CreatedAt, AddedBy)
SELECT p.Id, LOWER(LTRIM(RTRIM(u.Email))), u.FullName, N'owner', SYSUTCDATETIME(), N'Chuyển đổi 1w1'
FROM Projects p
JOIN AspNetUsers u ON u.Id = p.CreatedByUserId
WHERE u.Email IS NOT NULL AND LTRIM(RTRIM(u.Email)) <> N''
  AND NOT EXISTS (SELECT 1 FROM ProjectMembers m WHERE m.ProjectId = p.Id);");

            migrationBuilder.Sql(@"
INSERT INTO ProjectMembers (ProjectId, Email, DisplayName, Role, CreatedAt, AddedBy)
SELECT p.Id, LOWER(u.Email), u.FullName, N'owner', SYSUTCDATETIME(), N'Chuyển đổi 1w1'
FROM Projects p
CROSS JOIN (SELECT TOP 1 Email, FullName FROM AspNetUsers WHERE NormalizedEmail = N'LEAD@WIGO.VN') u
WHERE NOT EXISTS (SELECT 1 FROM ProjectMembers m WHERE m.ProjectId = p.Id);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MustChangePassword",
                table: "AspNetUsers");
        }
    }
}
