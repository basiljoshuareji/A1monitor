using A1.Monitor.Core.Models;
using A1.Monitor.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace A1.Monitor.Tests.Services;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Integration tests for the sample and alarm tables on a real SQL Server.
/// </summary>
/// <remarks>
/// Each test class run creates its own temporary database, applies the real migrations, and drops
/// the database at the end, so the Monitor database is never touched. The server is
/// <c>.\SQLEXPRESS</c> with Windows authentication, or the connection string in the environment
/// variable <c>A1_TEST_SQLSERVER</c> (it must point to the server, not to a database). When no SQL
/// Server can be reached, the tests are reported as inconclusive and do not fail.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class SqlServerIntegrationTests
{
    private static readonly DateTime T0 = new(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc);

    private static string? _databaseName;
    private static string? _connectionString;
    private static string? _unavailableReason;
    private static TestFactory? _factory;

    /// <summary>
    /// Makes contexts on the temporary SQL Server database.
    /// </summary>
    private sealed class TestFactory : IDbContextFactory<MonitorDbContext>
    {
        private readonly DbContextOptions<MonitorDbContext> _options;

        /// <summary>Creates the factory.</summary>
        /// <returns>Nothing.</returns>
        /// <param name="connectionString">The connection string of the temporary database.</param>
        /// <Exceptions>None.</Exceptions>
        public TestFactory(string connectionString)
        {
            _options = new DbContextOptionsBuilder<MonitorDbContext>().UseSqlServer(connectionString).Options;
        }

        /// <summary>Makes a new context.</summary>
        /// <returns>A new context; the caller disposes it.</returns>
        public MonitorDbContext CreateDbContext() => new(_options);
    }

    /// <summary>
    /// Creates a temporary database and applies all migrations. If no server answers, the reason is
    /// kept and every test is marked inconclusive.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="context">The MSTest context (not used).</param>
    /// <Exceptions>None; a failure to reach the server is kept as the reason.</Exceptions>
    [ClassInitialize]
    public static async Task CreateDatabase(TestContext context)
    {
        var server = Environment.GetEnvironmentVariable("A1_TEST_SQLSERVER")
            ?? @"Server=.\SQLEXPRESS;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=5";
        _databaseName = "MonitorTest_" + Guid.NewGuid().ToString("N");
        var builder = new SqlConnectionStringBuilder(server) { InitialCatalog = _databaseName };
        _connectionString = builder.ConnectionString;

        try
        {
            _factory = new TestFactory(_connectionString);
            await using var db = _factory.CreateDbContext();
            await db.Database.MigrateAsync(context.CancellationToken);
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException or TimeoutException)
        {
            _factory = null;
            _unavailableReason = "No SQL Server is available: " + ex.Message;
        }
    }

    /// <summary>Drops the temporary database.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None; a failed drop is ignored because the database has a unique name.</Exceptions>
    [ClassCleanup]
    public static async Task DropDatabase()
    {
        if (_factory is null)
        {
            return;
        }

        try
        {
            await using var db = _factory.CreateDbContext();
            await db.Database.EnsureDeletedAsync();
        }
        catch (SqlException)
        {
            // The name is unique, so a database that could not be dropped does no harm.
        }
    }

    /// <summary>Marks the test inconclusive when no SQL Server could be reached.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestInitialize]
    public void RequireServer()
    {
        if (_factory is null)
        {
            Assert.Inconclusive(_unavailableReason ?? "No SQL Server is available.");
        }
    }

    /// <summary>Makes a sample taken some seconds after T0.</summary>
    /// <returns>The new sample.</returns>
    /// <param name="seconds">Seconds after T0.</param>
    /// <param name="temperature">Temperature in degrees Celsius.</param>
    /// <Exceptions>None.</Exceptions>
    private static Sample Make(int seconds, double temperature) => new()
    {
        TimestampUtc = T0.AddSeconds(seconds).AddTicks(1234567),
        Temperature = temperature,
        Pressure = 987.65,
        Mode = DeviceMode.Simulation,
        TemperatureInRange = true,
        PressureInRange = false,
        TempLow = 15,
        TempHigh = 50,
        PresLow = 300,
        PresHigh = 900,
    };

    /// <summary>The migrations create the two tables, and the removed CurrentMa column is gone.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Migrations_CreateTheTables_WithoutTheCurrentMaColumn()
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT TABLE_NAME + '.' + COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME IN ('Samples', 'Alarms')";
        var columns = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                columns.Add(reader.GetString(0));
            }
        }

        CollectionAssert.Contains(columns, "Samples.TimestampUtc");
        CollectionAssert.Contains(columns, "Samples.TempHigh");
        CollectionAssert.Contains(columns, "Alarms.EndUtc");
        CollectionAssert.DoesNotContain(columns, "Samples.CurrentMa");
    }

    /// <summary>A sample keeps every field, the UTC kind and the full timestamp precision on SQL Server.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Sample_RoundTripsOnSqlServer()
    {
        var repository = new SampleRepository(_factory!);
        var sample = Make(0, 24.8);
        await repository.AddAsync(sample);

        var read = (await repository.GetRangeAsync(T0.AddSeconds(-1), T0.AddSeconds(1), 10))
            .Single(s => s.Id == sample.Id);

        Assert.AreEqual(sample.TimestampUtc, read.TimestampUtc);
        Assert.AreEqual(DateTimeKind.Utc, read.TimestampUtc.Kind);
        Assert.AreEqual(24.8, read.Temperature);
        Assert.AreEqual(987.65, read.Pressure);
        Assert.AreEqual(DeviceMode.Simulation, read.Mode);
        Assert.IsTrue(read.TemperatureInRange);
        Assert.IsFalse(read.PressureInRange);
        Assert.AreEqual(900.0, read.PresHigh);
    }

    /// <summary>
    /// A range query on SQL Server (it runs through the time index hint) is ordered, includes both ends, and
    /// gives the oldest rows when the limit cuts the range. The rows were saved out of order on purpose.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task SampleRange_IsOrderedAndLimitedOnSqlServer()
    {
        var repository = new SampleRepository(_factory!);
        var start = T0.AddHours(1);
        foreach (var seconds in new[] { 30, 10, 20, 0, 40 })
        {
            var sample = Make(0, 20 + seconds);
            sample.TimestampUtc = start.AddSeconds(seconds);
            await repository.AddAsync(sample);
        }

        var range = await repository.GetRangeAsync(start.AddSeconds(10), start.AddSeconds(30), 100);
        var limited = await repository.GetRangeAsync(start, start.AddSeconds(100), 2);

        CollectionAssert.AreEqual(new[] { 30.0, 40.0, 50.0 }, range.Select(s => s.Temperature).ToArray());
        CollectionAssert.AreEqual(new[] { 20.0, 30.0 }, limited.Select(s => s.Temperature).ToArray());
        Assert.IsTrue(limited.All(s => s.TimestampUtc.Kind == DateTimeKind.Utc));
    }

    /// <summary>An alarm is started, ended, acknowledged and listed on SQL Server, with its enums stored.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Alarm_LifeCycleWorksOnSqlServer()
    {
        var repository = new AlarmRepository(_factory!);
        var start = T0.AddHours(2);
        var alarm = new AlarmEvent
        {
            StartUtc = start,
            Quantity = AlarmQuantity.Pressure,
            Type = AlarmType.High,
            Value = 950,
            Limit = 900,
        };

        await repository.SaveAsync(alarm);
        Assert.IsGreaterThan(0, alarm.Id);

        alarm.EndUtc = start.AddSeconds(5);
        await repository.SaveAsync(alarm);
        Assert.IsTrue(await repository.AcknowledgeAsync(alarm.Id));

        var read = (await repository.GetRangeAsync(start.AddSeconds(-1), start.AddSeconds(1)))
            .Single(a => a.Id == alarm.Id);
        Assert.AreEqual(start.AddSeconds(5), read.EndUtc);
        Assert.AreEqual(AlarmQuantity.Pressure, read.Quantity);
        Assert.AreEqual(AlarmType.High, read.Type);
        Assert.AreEqual(950.0, read.Value);
        Assert.IsTrue(read.Acknowledged);
    }
}
