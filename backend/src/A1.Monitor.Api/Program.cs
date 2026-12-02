using A1.Monitor.Core.Device;
using A1.Monitor.Core.Settings;
using A1.Monitor.Infrastructure.Data;
using A1.Monitor.Infrastructure.Device;
using A1.Monitor.Infrastructure.Protocol;
using A1.Monitor.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Serilog.Events;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Start-up of the Monitor backend (Phase 2 foundation).
/// </summary>
/// <remarks>
/// Order: Serilog (rolling file in %APPDATA%\A1Monitor\logs, console only in
/// Development), dependency injection, settings load, database migration,
/// then the web host on localhost only. The device is the MockDevice until
/// the real serial adapter arrives (Device:Type in appsettings.json). The
/// connection string "ConnectionStrings:Monitor" comes from user secrets or
/// the environment and is never stored in source control. A database that is
/// down at start-up is logged and does not stop the application. The log is
/// flushed on exit.
/// </remarks>
//////////////////////////////////////////////////////////////////////////

var logDirectory = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "A1Monitor", "logs");

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.File(
        Path.Combine(logDirectory, "monitor-.log"),
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 30,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext} {Message:lj}{NewLine}{Exception}")
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((context, services, configuration) =>
    {
        configuration
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.File(
                Path.Combine(logDirectory, "monitor-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 30,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext} {Message:lj}{NewLine}{Exception}");

        if (context.HostingEnvironment.IsDevelopment())
        {
            configuration.WriteTo.Console();
        }
    });

    var connectionString = builder.Configuration.GetConnectionString("Monitor");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException(
            "The database connection string is missing. Set it with: dotnet user-secrets set \"ConnectionStrings:Monitor\" \"<connection string>\" (or the environment variable ConnectionStrings__Monitor).");
    }

    builder.Services.AddSingleton<Serilog.ILogger>(_ => Log.Logger);
    builder.Services.AddDbContext<MonitorDbContext>(options => options.UseSqlServer(connectionString));
    builder.Services.AddSingleton<ISettingsStore>(sp =>
        new JsonSettingsStore(JsonSettingsStore.DefaultFilePath(), sp.GetRequiredService<Serilog.ILogger>()));
    builder.Services.AddSingleton<IDeviceProtocol, CliProtocol>();

    var deviceType = builder.Configuration["Device:Type"] ?? "Mock";
    if (!deviceType.Equals("Mock", StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException(
            $"The device type '{deviceType}' is not available yet. Only 'Mock' exists in Phase 2; the serial adapter comes in Phase 3.");
    }

    builder.Services.AddSingleton<ISerialDevice>(sp => new MockDevice(sp.GetRequiredService<Serilog.ILogger>()));

    var app = builder.Build();

    var settingsStore = app.Services.GetRequiredService<ISettingsStore>();
    var loaded = settingsStore.Load();
    if (loaded.Warning is not null)
    {
        Log.Warning("Settings warning: {Warning}", loaded.Warning);
    }

    try
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MonitorDbContext>();
        db.Database.Migrate();
        Log.Information("Database is up to date.");
    }
    catch (Exception ex)
    {
        // A database that is down must not stop the live view (FR-DAT-05).
        Log.Error(ex, "The database could not be migrated at start-up. Samples will not be saved until it is available.");
    }

    app.MapGet("/api/health", async (MonitorDbContext db, ISettingsStore store) =>
    {
        bool databaseOk;
        try
        {
            databaseOk = await db.Database.CanConnectAsync();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Health check: the database is not reachable.");
            databaseOk = false;
        }

        return Results.Ok(new
        {
            status = "running",
            database = databaseOk ? "available" : "unavailable",
            settingsFile = store.FilePath,
        });
    });

    app.Run();
}
catch (Exception ex) when (ex is not Microsoft.Extensions.Hosting.HostAbortedException)
{
    // HostAbortedException is raised on purpose by the EF Core design-time tools, so it is not an error.
    Log.Fatal(ex, "The Monitor backend stopped during start-up.");
    return 1;
}
finally
{
    Log.CloseAndFlush();
}

return 0;
