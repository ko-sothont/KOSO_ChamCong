using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KDSO.ChamCong.Data.Migrations
{
    /// <inheritdoc />
    public partial class AttendanceLateApprover : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "late_approver_id",
                table: "attendance",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "late_approver_id",
                table: "attendance");
        }
    }
}
