using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace A1.Monitor.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddManualValuesFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ManualValues",
                table: "Samples",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ManualValues",
                table: "Samples");
        }
    }
}
