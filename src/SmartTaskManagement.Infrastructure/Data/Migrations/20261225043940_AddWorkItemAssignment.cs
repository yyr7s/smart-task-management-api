using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartTaskManagement.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkItemAssignment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AssignedToUserId",
                table: "work_items",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_work_items_TenantId_AssignedToUserId",
                table: "work_items",
                columns: new[] { "TenantId", "AssignedToUserId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_work_items_TenantId_AssignedToUserId",
                table: "work_items");

            migrationBuilder.DropColumn(
                name: "AssignedToUserId",
                table: "work_items");
        }
    }
}
