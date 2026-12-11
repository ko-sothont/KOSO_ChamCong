using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KDSO.ChamCong.Data.Migrations
{
    /// <inheritdoc />
    public partial class DataEdits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "data_edits",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    by_emp = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    by_email = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    table_name = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    row_key = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    action = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    changes = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_data_edits", x => x.id);
                    table.CheckConstraint("ck_data_edits_action", "action in ('insert','update','delete')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_data_edits_table_name_at",
                table: "data_edits",
                columns: new[] { "table_name", "at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "data_edits");
        }
    }
}
