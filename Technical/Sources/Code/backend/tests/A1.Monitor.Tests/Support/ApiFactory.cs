using A1.Monitor.Core.Device;
using A1.Monitor.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace A1.Monitor.Tests.Support;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Starts the real backend in memory for API tests, with a fake database, a fake port list and a
/// temporary settings file.
/// </summary>
/// <remarks>
/// The "Testing" environment skips the database migration, and Acquisition:Enabled=false switches the
/// loop off, so a test decides when a reading is taken. Everything else is the real wiring from
/// Program.cs: controllers, SignalR, the error handler, the services. Only the serial port is swapped for the mock device.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
internal sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "A1MonitorTests", "api-" + Guid.NewGuid().ToString("N"));

    /// <summary>The in-memory database that the repositories use.</summary>
    public TestDb Db { get; } = new();

    /// <summary>The port names that the API reports.</summary>
    public FakePortLister Ports { get; } = new("COM1", "COM14", "COM15");

    /// <summary>The path of the temporary settings file.</summary>
    public string SettingsPath => Path.Combine(_folder, "settings.json");

    /// <summary>
    /// Configures the host for tests.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="builder">The web host builder.</param>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Monitor", "Server=unused;Database=unused");
        builder.UseSetting("Acquisition:Enabled", "false");
        builder.UseSetting("Settings:Path", SettingsPath);
        builder.ConfigureTestServices(services =>
        {
            // The tests never open a real serial port: the mock device replaces SerialPortDevice.
            services.RemoveAll<ISerialDevice>();
            services.AddSingleton<ISerialDevice>(sp => new MockDevice(sp.GetRequiredService<Serilog.ILogger>()));
            services.RemoveAll<IDbContextFactory<MonitorDbContext>>();
            services.AddSingleton<IDbContextFactory<MonitorDbContext>>(Db);
            services.RemoveAll<IPortLister>();
            services.AddSingleton<IPortLister>(Ports);
        });
    }

    /// <summary>
    /// Removes the temporary folder when the host is disposed.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="disposing">True when called from Dispose.</param>
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_folder))
        {
            try
            {
                Directory.Delete(_folder, recursive: true);
            }
            catch (IOException)
            {
                // A log or settings file may still be open; the folder is in the temp directory anyway.
            }
        }
    }
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A port lister with a fixed list.
/// </summary>
//////////////////////////////////////////////////////////////////////////
internal sealed class FakePortLister : IPortLister
{
    private readonly string[] _names;

    /// <summary>
    /// Creates the lister.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="names">The port names to report.</param>
    public FakePortLister(params string[] names)
    {
        _names = names;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> GetPortNames() => _names;
}
