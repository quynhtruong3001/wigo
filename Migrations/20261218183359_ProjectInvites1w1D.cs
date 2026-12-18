using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wigo.Migrations
{
    /// <inheritdoc />
    public partial class ProjectInvites1w1D : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DisabledAt",
                table: "ProjectMembers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DisabledByName",
                table: "ProjectMembers",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DisabledNote",
                table: "ProjectMembers",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DisabledReason",
                table: "ProjectMembers",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "ProjectMembers",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "active");

            migrationBuilder.CreateTable(
                name: "ProjectInvites",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProjectId = table.Column<int>(type: "int", nullable: false),
                    Token = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Role = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Label = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    MaxUses = table.Column<int>(type: "int", nullable: true),
                    UseCount = table.Column<int>(type: "int", nullable: false),
                    RevokedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectInvites", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProjectInvites_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProjectJoinRequests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProjectId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    InviteId = table.Column<int>(type: "int", nullable: true),
                    RequestedRole = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    DecisionNote = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecidedByName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectJoinRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProjectJoinRequests_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProjectJoinRequests_ProjectInvites_InviteId",
                        column: x => x.InviteId,
                        principalTable: "ProjectInvites",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ProjectJoinRequests_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectInvites_ProjectId",
                table: "ProjectInvites",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectInvites_Token",
                table: "ProjectInvites",
                column: "Token",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectJoinRequests_InviteId",
                table: "ProjectJoinRequests",
                column: "InviteId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectJoinRequests_ProjectId_Status",
                table: "ProjectJoinRequests",
                columns: new[] { "ProjectId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectJoinRequests_ProjectId_UserId",
                table: "ProjectJoinRequests",
                columns: new[] { "ProjectId", "UserId" },
                unique: true,
                filter: "[Status] = 'pending'");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectJoinRequests_UserId",
                table: "ProjectJoinRequests",
                column: "UserId");

            // Từ đợt D quyền chỉ khớp theo UserId: gắn lại các dòng cấp trước theo email cho người đã đăng ký từ sau đợt C.
            // Dòng nào vẫn UserId NULL sau bước này ở lại bảng nhưng không còn hiệu lực (Share hiển thị "cấp trước kiểu cũ").
            migrationBuilder.Sql(@"
UPDATE m SET m.UserId = u.Id
FROM ProjectMembers m
JOIN AspNetUsers u ON u.NormalizedEmail = UPPER(m.Email)
WHERE m.UserId IS NULL AND m.Email IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM ProjectMembers o WHERE o.ProjectId = m.ProjectId AND o.UserId = u.Id);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProjectJoinRequests");

            migrationBuilder.DropTable(
                name: "ProjectInvites");

            migrationBuilder.DropColumn(
                name: "DisabledAt",
                table: "ProjectMembers");

            migrationBuilder.DropColumn(
                name: "DisabledByName",
                table: "ProjectMembers");

            migrationBuilder.DropColumn(
                name: "DisabledNote",
                table: "ProjectMembers");

            migrationBuilder.DropColumn(
                name: "DisabledReason",
                table: "ProjectMembers");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "ProjectMembers");
        }
    }
}
