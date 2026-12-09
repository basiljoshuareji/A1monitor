using System.Text.Json.Serialization;
using A1.Monitor.Api.Errors;
using A1.Monitor.Api.Hubs;
using A1.Monitor.Core.Alarms;
using A1.Monitor.Core.Data;
using A1.Monitor.Core.Device;
using A1.Monitor.Core.Live;
using A1.Monitor.Core.Settings;
using A1.Monitor.Infrastructure.Data;
using A1.Monitor.Infrastructure.Device;
using A1.Monitor.Infrastructure.Protocol;
using A1.Monitor.Infrastructure.Services;
using A1.Monitor.Infrastructure.Settings;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Serilog.Events;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Start-up of the Monitor backend: wiring of all services, the REST API and the SignalR hub.
/// </summary>
/// <remarks>
/// Order: Serilog (rolling file in %APPDATA%\A1Monitor\logs; console only in
/// Development; no file in the "Testing" environment), dependency injection, the
/// web host on localhost only, then the database migration and the acquisition
/// loop. The device is always the real serial port (SerialPortDevice). The connection string "ConnectionStrings:Monitor" comes from user
/// secrets or the environment and is never in source control. A database that is
/// down at start-up is logged and does not stop the application. The log is flushed
/// and the port is released on exit. In the "Testing" environment the migration is
/// skipped, and Acquisition:Enabled=false switches the loop off. Each host makes its
/// own logger (no frozen shared bootstrap logger), so several hosts can run in one
/// process, as in the API tests.
/// </remarks>
//////////////////////////////////////////////////////////////////////////

var builder = WebApplication.CreateBuilder(args);

// Logging:MinimumLevel (Debug, Information, Warning, ...) sets how much is logged; the default is
// Information. Debug also writes every polled command and reply (the serial traffic, FR-LOG-03).
var minimumLevel = Enum.TryParse<LogEventLevel>(builder.Configuration["Logging:MinimumLevel"], ignoreCase: true, out var configuredLevel)
    ? configuredLevel
    : LogEventLevel.Information;
var loggerConfiguration = new LoggerConfiguration()
    .MinimumLevel.Is(minimumLevel)
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
    .Enrich.FromLogContext();
if (!builder.Environment.IsEnvironment("Testing")) //logs are not saved for testing
{
    // the path is %APPDATA%\A1Monitor\logs
    var logDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "A1Monitor", "logs");
    loggerConfiguration.WriteTo.File(
        Path.Combine(logDirectory, "monitor-.log"),
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 30,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext} {Message:lj}{NewLine}{Exception}");
}

if (builder.Environment.IsDevelopment())
{
    loggerConfiguration.WriteTo.Console();
}

var logger = loggerConfiguration.CreateLogger();
builder.Host.UseSerilog(logger);

try
{
    // to make db connection, we need connection string
    var connectionString = builder.Configuration.GetConnectionString("Monitor");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException(
            "The database connection string is missing. Set it with: dotnet user-secrets set \"ConnectionStrings:Monitor\" \"<connection string>\" (or the environment variable ConnectionStrings__Monitor).");
    }

    // singleton scope for logging and timeprovider. 
    var services = builder.Services;
    services.AddSingleton<Serilog.ILogger>(logger);
    services.AddSingleton(TimeProvider.System);

    // Data
    services.AddDbContextFactory<MonitorDbContext>(options => options.UseSqlServer(connectionString));
    services.AddSingleton<ISampleRepository, SampleRepository>(); //This tells the container to create one SampleRepository 
    // and give it to anything that asks for an ISampleRepository
    services.AddSingleton<IAlarmRepository, AlarmRepository>();

    // Settings, alarms and live state
    services.AddSingleton<ISettingsStore>(sp => new JsonSettingsStore(
        builder.Configuration["Settings:Path"] ?? JsonSettingsStore.DefaultFilePath(),
        sp.GetRequiredService<Serilog.ILogger>()));
    services.AddSingleton<SettingsService>();
    services.AddSingleton<AlarmEngine>();
    services.AddSingleton<LiveState>();

    // Device
    services.AddSingleton<IDeviceProtocol, CliProtocol>();
    services.AddSingleton<IPortLister, SystemPortLister>();
    services.AddSingleton<ISerialDevice>(sp => new SerialPortDevice(sp.GetRequiredService<Serilog.ILogger>()));

    // Application services
    //This block registers the backend's main services with dependency injection and starts the polling loop.
    
    // turns on SignalR
    services.AddSignalR().AddJsonProtocol(options => options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
    
    //any class that asks for ILiveNotifier gets the SignalR implementation. 
    // This is how AcquisitionService reaches the browsers without knowing about SignalR.
    services.AddSingleton<ILiveNotifier, SignalRLiveNotifier>();
    services.AddSingleton(sp => new DeviceSessionService(
        sp.GetRequiredService<ISerialDevice>(),
        sp.GetRequiredService<IDeviceProtocol>(),
        sp.GetRequiredService<SettingsService>(),
        sp.GetRequiredService<ILiveNotifier>(),
        sp.GetRequiredService<Serilog.ILogger>(),
        //When a command gets no reply within 1 s, RunCycleAsync counts a timeout 
        TimeSpan.FromMilliseconds(builder.Configuration.GetValue("Device:ReplyTimeoutMs", 1000))));
    services.AddSingleton<AlarmService>();
    services.AddSingleton<ArchiveService>();
    services.AddSingleton(sp => new AcquisitionService(
        sp.GetRequiredService<DeviceSessionService>(),
        sp.GetRequiredService<SettingsService>(),
        sp.GetRequiredService<AlarmEngine>(),
        sp.GetRequiredService<ISampleRepository>(),
        sp.GetRequiredService<IAlarmRepository>(),
        sp.GetRequiredService<ILiveNotifier>(),
        sp.GetRequiredService<LiveState>(),
        sp.GetRequiredService<Serilog.ILogger>(),
        sp.GetRequiredService<TimeProvider>()));
    if (builder.Configuration.GetValue("Acquisition:Enabled", true))
    {
        services.AddHostedService(sp => sp.GetRequiredService<AcquisitionService>());
    }


    // Web
    services
        .AddControllers()
        .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
        .ConfigureApiBehaviorOptions(options =>
        {
            options.InvalidModelStateResponseFactory = context =>
            {
                // Technical parser messages are replaced by a plain sentence.
                var errors = context.ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .Where(m => !string.IsNullOrWhiteSpace(m) && !m.Contains("JSON", StringComparison.OrdinalIgnoreCase) && !m.Contains("$.", StringComparison.Ordinal))
                    .Distinct()
                    .ToList();
                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "The request is not valid.",
                    Detail = "The request could not be read. Please check the values and try again.",
                };
                problem.Extensions["errors"] = errors;
                return new BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
            };
        });
    services.AddExceptionHandler<GlobalExceptionHandler>();
    services.AddProblemDetails();
    services.AddOpenApi();
    services.AddCors(options => options.AddPolicy(
        "AngularDev",
        policy => policy.WithOrigins("http://localhost:4200").AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
        //a rule that tells browsers which methods are allowed to call the backend.

        // browsers block a page on one origin (http://localhost:4200, the Angular dev server) from calling a 
        // different origin (http://localhost:5034, the backend) unless the backend explicitly allows it

    var app = builder.Build();

    var settings = app.Services.GetRequiredService<SettingsService>();
    if (settings.LoadWarning is not null)
    {
        logger.Warning("Settings warning: {Warning}", settings.LoadWarning);
    }

    var notifier = app.Services.GetRequiredService<ILiveNotifier>();
    settings.Changed += changed => _ = notifier.ConfigChangedAsync(changed);

    if (!app.Environment.IsEnvironment("Testing"))
    {
        try
        {
            var factory = app.Services.GetRequiredService<IDbContextFactory<MonitorDbContext>>();
            await using var db = await factory.CreateDbContextAsync();
            await db.Database.MigrateAsync();
            logger.Information("Database is up to date.");

            // The alarm engine keeps its alarms in memory, so an alarm that was active when the backend last stopped has no end time yet.
            var closed = await app.Services.GetRequiredService<IAlarmRepository>().CloseOpenAsync();
            if (closed > 0)
            {
                logger.Information("{Count} alarm(s) from the previous run had no end time and were ended.", closed);
            }
        }
        catch (Exception ex)
        {
            // A database that is down must not stop the live view (FR-DAT-05).
            logger.Error(ex, "The database could not be migrated at start-up. Samples will not be saved until it is available.");
        }
    }

    app.UseExceptionHandler();
    app.UseCors("AngularDev");
    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
        app.UseStaticFiles();
    }

    app.MapControllers();
    app.MapHub<MonitorHub>("/hubs/monitor"); // The browser connects to /hubs/monitor (MonitorHub).

    await app.RunAsync();
}
catch (Exception ex) when (ex is not Microsoft.Extensions.Hosting.HostAbortedException)
{
    // HostAbortedException is raised on purpose by the EF Core design-time tools, so it is not an error.
    logger.Fatal(ex, "The Monitor backend stopped during start-up.");
    return 1;
}
finally
{
    logger.Dispose();
}

return 0;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Makes the Program type visible to the API tests (WebApplicationFactory).
/// </summary>
/// <remarks>
/// The class is empty. The start-up code above is compiled into the other
/// part of this class, which the compiler generates.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public partial class Program
{
}
