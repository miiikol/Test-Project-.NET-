using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DataversePrototype.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mnt_User",
                columns: table => new
                {
                    mnt_Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    mnt_EmployeeNo = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    mnt_Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    mnt_Email = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    mnt_Role = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    mnt_Department = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mnt_User", x => x.mnt_Id);
                });

            migrationBuilder.CreateTable(
                name: "mnt_Ticket",
                columns: table => new
                {
                    mnt_Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    mnt_TicketNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    mnt_Title = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    mnt_Device = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    mnt_Department = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    mnt_Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    mnt_Priority = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    mnt_RequesterId = table.Column<Guid>(type: "TEXT", nullable: false),
                    mnt_AssigneeId = table.Column<Guid>(type: "TEXT", nullable: true),
                    mnt_CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    mnt_ClosedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    mnt_ApprovalRequired = table.Column<bool>(type: "INTEGER", nullable: false),
                    mnt_Version = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mnt_Ticket", x => x.mnt_Id);
                    table.ForeignKey(
                        name: "FK_mnt_Ticket_mnt_User_mnt_AssigneeId",
                        column: x => x.mnt_AssigneeId,
                        principalTable: "mnt_User",
                        principalColumn: "mnt_Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_mnt_Ticket_mnt_User_mnt_RequesterId",
                        column: x => x.mnt_RequesterId,
                        principalTable: "mnt_User",
                        principalColumn: "mnt_Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mnt_Approval",
                columns: table => new
                {
                    mnt_Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    mnt_TicketId = table.Column<Guid>(type: "TEXT", nullable: false),
                    mnt_ApproverId = table.Column<Guid>(type: "TEXT", nullable: false),
                    mnt_Decision = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    mnt_Comment = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    mnt_DecidedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    mnt_CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mnt_Approval", x => x.mnt_Id);
                    table.ForeignKey(
                        name: "FK_mnt_Approval_mnt_Ticket_mnt_TicketId",
                        column: x => x.mnt_TicketId,
                        principalTable: "mnt_Ticket",
                        principalColumn: "mnt_Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_mnt_Approval_mnt_User_mnt_ApproverId",
                        column: x => x.mnt_ApproverId,
                        principalTable: "mnt_User",
                        principalColumn: "mnt_Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mnt_TicketHistory",
                columns: table => new
                {
                    mnt_Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    mnt_TicketId = table.Column<Guid>(type: "TEXT", nullable: false),
                    mnt_Action = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    mnt_ChangedById = table.Column<Guid>(type: "TEXT", nullable: true),
                    mnt_ChangedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    mnt_Note = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mnt_TicketHistory", x => x.mnt_Id);
                    table.ForeignKey(
                        name: "FK_mnt_TicketHistory_mnt_Ticket_mnt_TicketId",
                        column: x => x.mnt_TicketId,
                        principalTable: "mnt_Ticket",
                        principalColumn: "mnt_Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_mnt_TicketHistory_mnt_User_mnt_ChangedById",
                        column: x => x.mnt_ChangedById,
                        principalTable: "mnt_User",
                        principalColumn: "mnt_Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_mnt_Approval_mnt_ApproverId",
                table: "mnt_Approval",
                column: "mnt_ApproverId");

            migrationBuilder.CreateIndex(
                name: "IX_mnt_Approval_mnt_TicketId_mnt_Decision",
                table: "mnt_Approval",
                columns: new[] { "mnt_TicketId", "mnt_Decision" });

            migrationBuilder.CreateIndex(
                name: "IX_mnt_Ticket_mnt_AssigneeId",
                table: "mnt_Ticket",
                column: "mnt_AssigneeId");

            migrationBuilder.CreateIndex(
                name: "IX_mnt_Ticket_mnt_RequesterId",
                table: "mnt_Ticket",
                column: "mnt_RequesterId");

            migrationBuilder.CreateIndex(
                name: "IX_mnt_Ticket_mnt_Status",
                table: "mnt_Ticket",
                column: "mnt_Status");

            migrationBuilder.CreateIndex(
                name: "IX_mnt_Ticket_mnt_TicketNumber",
                table: "mnt_Ticket",
                column: "mnt_TicketNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_mnt_TicketHistory_mnt_ChangedById",
                table: "mnt_TicketHistory",
                column: "mnt_ChangedById");

            migrationBuilder.CreateIndex(
                name: "IX_mnt_TicketHistory_mnt_TicketId_mnt_ChangedAt",
                table: "mnt_TicketHistory",
                columns: new[] { "mnt_TicketId", "mnt_ChangedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_mnt_User_mnt_EmployeeNo",
                table: "mnt_User",
                column: "mnt_EmployeeNo",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mnt_Approval");

            migrationBuilder.DropTable(
                name: "mnt_TicketHistory");

            migrationBuilder.DropTable(
                name: "mnt_Ticket");

            migrationBuilder.DropTable(
                name: "mnt_User");
        }
    }
}
