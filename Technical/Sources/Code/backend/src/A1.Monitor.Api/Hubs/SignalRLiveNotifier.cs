using A1.Monitor.Core.Alarms;
using A1.Monitor.Core.Device;
using A1.Monitor.Core.Live;
using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;
using Microsoft.AspNetCore.SignalR;
using ILogger = Serilog.ILogger;

namespace A1.Monitor.Api.Hubs;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Sends the live events to every connected browser through the SignalR hub.
/// </summary>
/// <remarks>
/// A failure to send (for example a browser that just closed) is logged and
/// never reaches the caller, so it can never stop monitoring. Payloads: sample
/// is the Sample; alarm is { kind, alarm }; connectionState is the
/// ConnectionStatus; modeChanged is { mode }; configChanged is the AppSettings;
/// error is { level, message }. Enums are sent as text.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class SignalRLiveNotifier : ILiveNotifier
{
    private readonly IHubContext<MonitorHub> _hub;
    private readonly ILogger _logger;

    /// <summary>
    /// Creates the notifier.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="hub">The hub context used to reach the clients.</param>
    /// <param name="logger">The Serilog logger.</param>
    /// <Exceptions>
    /// ArgumentNullException when an argument is null.
    /// </Exceptions>
    public SignalRLiveNotifier(IHubContext<MonitorHub> hub, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(logger);
        _hub = hub;
        _logger = logger.ForContext<SignalRLiveNotifier>();
    }

    /// <inheritdoc />
    /// The 6 signalR events
    public Task SampleAsync(Sample sample) => SendAsync("sample", sample);

    /// <inheritdoc />
    public Task AlarmAsync(AlarmChange change) => SendAsync("alarm", new { kind = change.Kind, alarm = change.Alarm });

    /// <inheritdoc />
    public Task ConnectionStateAsync(ConnectionStatus status) => SendAsync("connectionState", status);

    /// <inheritdoc />
    public Task ModeChangedAsync(DeviceMode mode) => SendAsync("modeChanged", new { mode });

    /// <inheritdoc />
    ///  The HTTP call makes the change, and SignalR only announces it.
    public Task ConfigChangedAsync(AppSettings settings) => SendAsync("configChanged", settings);

    /// <inheritdoc />
    public Task ErrorAsync(NoticeLevel level, string message) => SendAsync("error", new { level, message });

    /// <summary>
    /// Sends one event with its payload to every connected browser.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="method">The name of the event that the browser listens for.</param>
    /// <param name="payload">The data sent with the event.</param>
    /// <Exceptions>None.</Exceptions>
    /// <remarks>
    /// A failure to send is logged as a warning and swallowed, so the caller
    /// is never stopped by a browser that went away.
    /// </remarks>
    private async Task SendAsync(string method, object payload)
    {
        try
        {
            await _hub.Clients.All.SendAsync(method, payload); // all connected tabs
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "The live event '{Event}' could not be sent.", method);
        }
    }
}
