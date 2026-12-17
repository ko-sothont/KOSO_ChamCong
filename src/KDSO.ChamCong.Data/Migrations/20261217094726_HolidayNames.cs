using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KDSO.ChamCong.Data.Migrations
{
    /// <inheritdoc />
    public partial class HolidayNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "holiday_names",
                table: "company_settings",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "holiday_names",
                table: "company_settings");
        }
    }
}
