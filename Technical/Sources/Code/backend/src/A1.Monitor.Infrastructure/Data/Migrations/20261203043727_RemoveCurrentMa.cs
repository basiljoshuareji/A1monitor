using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace A1.Monitor.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveCurrentMa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CurrentMa",
                table: "Samples");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "CurrentMa",
                table: "Samples",
                type: "float",
                nullable: false,
                defaultValue: 0.0);
        }
    }
}
