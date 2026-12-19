using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wigo.Migrations
{
    /// <inheritdoc />
    public partial class Sponsors1w32 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TargetUserId",
                table: "LeadNotifications",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SponsorBenefits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProjectId = table.Column<int>(type: "int", nullable: false),
                    FundingSourceId = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    DueDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    ProofUrls = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    ProofLink = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IsPublic = table.Column<bool>(type: "bit", nullable: false),
                    CreatedByName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SponsorBenefits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SponsorBenefits_FundingSources_FundingSourceId",
                        column: x => x.FundingSourceId,
                        principalTable: "FundingSources",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_SponsorBenefits_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SponsorContributions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProjectId = table.Column<int>(type: "int", nullable: false),
                    FundingSourceId = table.Column<int>(type: "int", nullable: false),
                    SubmittedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    SubmittedByName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    TransferDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ProofUrls = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    ReviewedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ReviewedByName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RejectReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SponsorContributions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SponsorContributions_FundingSources_FundingSourceId",
                        column: x => x.FundingSourceId,
                        principalTable: "FundingSources",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_SponsorContributions_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SponsorQuestions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProjectId = table.Column<int>(type: "int", nullable: false),
                    ExpenseId = table.Column<int>(type: "int", nullable: false),
                    AskerUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    AskerName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    Question = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Answer = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    AnsweredByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    AnsweredByName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    AskedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AnsweredAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SponsorQuestions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SponsorQuestions_Expenses_ExpenseId",
                        column: x => x.ExpenseId,
                        principalTable: "Expenses",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_SponsorQuestions_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SponsorSourceLinks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProjectMemberId = table.Column<int>(type: "int", nullable: false),
                    FundingSourceId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SponsorSourceLinks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SponsorSourceLinks_FundingSources_FundingSourceId",
                        column: x => x.FundingSourceId,
                        principalTable: "FundingSources",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_SponsorSourceLinks_ProjectMembers_ProjectMemberId",
                        column: x => x.ProjectMemberId,
                        principalTable: "ProjectMembers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LeadNotifications_TargetUserId",
                table: "LeadNotifications",
                column: "TargetUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SponsorBenefits_FundingSourceId",
                table: "SponsorBenefits",
                column: "FundingSourceId");

            migrationBuilder.CreateIndex(
                name: "IX_SponsorBenefits_ProjectId_FundingSourceId",
                table: "SponsorBenefits",
                columns: new[] { "ProjectId", "FundingSourceId" });

            migrationBuilder.CreateIndex(
                name: "IX_SponsorContributions_FundingSourceId",
                table: "SponsorContributions",
                column: "FundingSourceId");

            migrationBuilder.CreateIndex(
                name: "IX_SponsorContributions_ProjectId_Status",
                table: "SponsorContributions",
                columns: new[] { "ProjectId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_SponsorQuestions_ExpenseId",
                table: "SponsorQuestions",
                column: "ExpenseId");

            migrationBuilder.CreateIndex(
                name: "IX_SponsorQuestions_ProjectId_AnsweredAt",
                table: "SponsorQuestions",
                columns: new[] { "ProjectId", "AnsweredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SponsorSourceLinks_FundingSourceId",
                table: "SponsorSourceLinks",
                column: "FundingSourceId");

            migrationBuilder.CreateIndex(
                name: "IX_SponsorSourceLinks_ProjectMemberId_FundingSourceId",
                table: "SponsorSourceLinks",
                columns: new[] { "ProjectMemberId", "FundingSourceId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SponsorBenefits");

            migrationBuilder.DropTable(
                name: "SponsorContributions");

            migrationBuilder.DropTable(
                name: "SponsorQuestions");

            migrationBuilder.DropTable(
                name: "SponsorSourceLinks");

            migrationBuilder.DropIndex(
                name: "IX_LeadNotifications_TargetUserId",
                table: "LeadNotifications");

            migrationBuilder.DropColumn(
                name: "TargetUserId",
                table: "LeadNotifications");
        }
    }
}
