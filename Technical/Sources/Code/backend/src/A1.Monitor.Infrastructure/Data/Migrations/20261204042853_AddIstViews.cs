using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace A1.Monitor.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Adds the read-only views SamplesIst and AlarmsIst for people who read the database in a SQL client:
    /// the time columns are in IST (UTC+05:30) and the UTC columns are not shown. The application does not use the views.
    /// </summary>
    public partial class AddIstViews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE VIEW dbo.SamplesIst AS
SELECT Id, TimestampIst, Temperature, Pressure, Mode, TemperatureInRange, PressureInRange,
       TempLow, TempHigh, PresLow, PresHigh
FROM dbo.Samples");

            migrationBuilder.Sql(@"
CREATE VIEW dbo.AlarmsIst AS
SELECT Id, StartIst, EndIst, Quantity, Type, Value, Limit, Acknowledged
FROM dbo.Alarms");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW dbo.AlarmsIst");
            migrationBuilder.Sql("DROP VIEW dbo.SamplesIst");
        }
    }
}
