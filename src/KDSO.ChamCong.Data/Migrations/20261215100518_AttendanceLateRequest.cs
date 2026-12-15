using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KDSO.ChamCong.Data.Migrations
{
    /// <inheritdoc />
    public partial class AttendanceLateRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "late_decided_at",
                table: "attendance",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "late_decided_by",
                table: "attendance",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "late_reason",
                table: "attendance",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "late_requested_at",
                table: "attendance",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "late_status",
                table: "attendance",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "late_decided_at",
                table: "attendance");

            migrationBuilder.DropColumn(
                name: "late_decided_by",
                table: "attendance");

            migrationBuilder.DropColumn(
                name: "late_reason",
                table: "attendance");

            migrationBuilder.DropColumn(
                name: "late_requested_at",
                table: "attendance");

            migrationBuilder.DropColumn(
                name: "late_status",
                table: "attendance");
        }
    }
}
