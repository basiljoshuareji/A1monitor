using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace A1.Monitor.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddIstColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "TimestampIst",
                table: "Samples",
                type: "datetime2",
                nullable: false,
                computedColumnSql: "DATEADD(MINUTE, 330, [TimestampUtc])");

            migrationBuilder.AddColumn<DateTime>(
                name: "EndIst",
                table: "Alarms",
                type: "datetime2",
                nullable: true,
                computedColumnSql: "DATEADD(MINUTE, 330, [EndUtc])");

            migrationBuilder.AddColumn<DateTime>(
                name: "StartIst",
                table: "Alarms",
                type: "datetime2",
                nullable: false,
                computedColumnSql: "DATEADD(MINUTE, 330, [StartUtc])");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TimestampIst",
                table: "Samples");

            migrationBuilder.DropColumn(
                name: "EndIst",
                table: "Alarms");

            migrationBuilder.DropColumn(
                name: "StartIst",
                table: "Alarms");
        }
    }
}
