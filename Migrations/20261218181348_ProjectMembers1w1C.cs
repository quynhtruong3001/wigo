using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wigo.Migrations
{
    /// <inheritdoc />
    public partial class ProjectMembers1w1C : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProjectMembers_ProjectId_Email",
                table: "ProjectMembers");

            migrationBuilder.AlterColumn<string>(
                name: "Email",
                table: "ProjectMembers",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(256)",
                oldMaxLength: 256);

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "ProjectMembers",
                type: "nvarchar(450)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMembers_ProjectId_Email",
                table: "ProjectMembers",
                columns: new[] { "ProjectId", "Email" },
                unique: true,
                filter: "[Email] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMembers_ProjectId_UserId",
                table: "ProjectMembers",
                columns: new[] { "ProjectId", "UserId" },
                unique: true,
                filter: "[UserId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMembers_UserId",
                table: "ProjectMembers",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_ProjectMembers_AspNetUsers_UserId",
                table: "ProjectMembers",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            // Backfill (a): gắn dòng thành viên cũ (khớp email) với tài khoản.
            migrationBuilder.Sql(@"
UPDATE m SET m.UserId = u.Id
FROM ProjectMembers m
JOIN AspNetUsers u ON u.NormalizedEmail = UPPER(m.Email)
WHERE m.UserId IS NULL AND m.Email IS NOT NULL;");

            // Backfill (b): ai đã từng nộp giao dịch vào một dự án (tài khoản Thành viên) thì giữ quyền nộp: thêm dòng submitter.
            migrationBuilder.Sql(@"
INSERT INTO ProjectMembers (ProjectId, UserId, Email, DisplayName, Role, CreatedAt, AddedBy)
SELECT x.ProjectId, u.Id, NULLIF(LOWER(LTRIM(RTRIM(u.Email))), ''), u.FullName, N'submitter', SYSUTCDATETIME(), N'Tự động (1w1 đợt C)'
FROM (SELECT DISTINCT e.ProjectId, e.CreatedByUserId AS UserId FROM Expenses e WHERE e.CreatedByUserId IS NOT NULL) x
JOIN AspNetUsers u ON u.Id = x.UserId
WHERE EXISTS (SELECT 1 FROM AspNetUserRoles ur JOIN AspNetRoles r ON r.Id = ur.RoleId WHERE ur.UserId = u.Id AND r.Name = N'Member')
  AND NOT EXISTS (SELECT 1 FROM ProjectMembers m WHERE m.ProjectId = x.ProjectId AND m.UserId = u.Id)
  AND NOT EXISTS (SELECT 1 FROM ProjectMembers m WHERE m.ProjectId = x.ProjectId AND m.Email IS NOT NULL AND u.Email IS NOT NULL AND m.Email = LOWER(LTRIM(RTRIM(u.Email))));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Dòng do backfill thêm và dòng không có email (cột Email quay lại NOT NULL) bị xóa.
            migrationBuilder.Sql("DELETE FROM ProjectMembers WHERE AddedBy = N'Tự động (1w1 đợt C)' OR Email IS NULL;");

            migrationBuilder.DropForeignKey(
                name: "FK_ProjectMembers_AspNetUsers_UserId",
                table: "ProjectMembers");

            migrationBuilder.DropIndex(
                name: "IX_ProjectMembers_ProjectId_Email",
                table: "ProjectMembers");

            migrationBuilder.DropIndex(
                name: "IX_ProjectMembers_ProjectId_UserId",
                table: "ProjectMembers");

            migrationBuilder.DropIndex(
                name: "IX_ProjectMembers_UserId",
                table: "ProjectMembers");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "ProjectMembers");

            migrationBuilder.AlterColumn<string>(
                name: "Email",
                table: "ProjectMembers",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(256)",
                oldMaxLength: 256,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMembers_ProjectId_Email",
                table: "ProjectMembers",
                columns: new[] { "ProjectId", "Email" },
                unique: true);
        }
    }
}
