using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KDSO.ChamCong.Data.Migrations
{
    /// <inheritdoc />
    public partial class LeaveHours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_leave_part",
                table: "leave_requests");

            migrationBuilder.DropCheckConstraint(
                name: "ck_attendance_leave_part",
                table: "attendance");

            migrationBuilder.AddColumn<TimeSpan>(
                name: "from_time",
                table: "leave_requests",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<TimeSpan>(
                name: "to_time",
                table: "leave_requests",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<TimeSpan>(
                name: "leave_from",
                table: "attendance",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<TimeSpan>(
                name: "leave_to",
                table: "attendance",
                type: "time",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_leave_part",
                table: "leave_requests",
                sql: "part in ('full','am','pm','hours')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_attendance_leave_part",
                table: "attendance",
                sql: "leave_part in ('full','am','pm','half','hours')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_leave_part",
                table: "leave_requests");

            migrationBuilder.DropCheckConstraint(
                name: "ck_attendance_leave_part",
                table: "attendance");

            migrationBuilder.DropColumn(
                name: "from_time",
                table: "leave_requests");

            migrationBuilder.DropColumn(
                name: "to_time",
                table: "leave_requests");

            migrationBuilder.DropColumn(
                name: "leave_from",
                table: "attendance");

            migrationBuilder.DropColumn(
                name: "leave_to",
                table: "attendance");

            migrationBuilder.AddCheckConstraint(
                name: "ck_leave_part",
                table: "leave_requests",
                sql: "part in ('full','am','pm')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_attendance_leave_part",
                table: "attendance",
                sql: "leave_part in ('full','am','pm','half')");
        }
    }
}
