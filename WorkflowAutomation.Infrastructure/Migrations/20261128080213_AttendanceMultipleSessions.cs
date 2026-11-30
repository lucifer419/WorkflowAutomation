using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowAutomation.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AttendanceMultipleSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Attendances_UserId_WorkDate",
                table: "Attendances");

            migrationBuilder.CreateIndex(
                name: "IX_Attendances_UserId",
                table: "Attendances",
                column: "UserId",
                unique: true,
                filter: "[CheckOutTime] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Attendances_UserId_WorkDate",
                table: "Attendances",
                columns: new[] { "UserId", "WorkDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Attendances_UserId",
                table: "Attendances");

            migrationBuilder.DropIndex(
                name: "IX_Attendances_UserId_WorkDate",
                table: "Attendances");

            migrationBuilder.CreateIndex(
                name: "IX_Attendances_UserId_WorkDate",
                table: "Attendances",
                columns: new[] { "UserId", "WorkDate" },
                unique: true);
        }
    }
}
