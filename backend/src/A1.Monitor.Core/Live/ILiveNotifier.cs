using A1.Monitor.Core.Alarms;
using A1.Monitor.Core.Device;
using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;

namespace A1.Monitor.Core.Live;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Sends live events to the UI. The real implementation uses SignalR.
/// </summary>
/// <remarks>
/// The event names on the wire are sample, alarm, connectionState,
/// modeChanged, configChanged and error. The services call this interface,
/// so they can be tested without a web server. A failing notifier must never
/// stop monitoring, so implementations catch their own errors.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public interface ILiveNotifier
{
    /// <summary>Sends a new sample (event "sample").</summary>
    /// <returns>A task that finishes when the event has been handed on.</returns>
    /// <param name="sample">The sample.</param>
    /// <Exceptions>None.</Exceptions>
    Task SampleAsync(Sample sample);

    /// <summary>Sends an alarm start or end (event "alarm").</summary>
    /// <returns>A task that finishes when the event has been handed on.</returns>
    /// <param name="change">The change.</param>
    /// <Exceptions>None.</Exceptions>
    Task AlarmAsync(AlarmChange change);

    /// <summary>Sends the connection status (event "connectionState").</summary>
    /// <returns>A task that finishes when the event has been handed on.</returns>
    /// <param name="status">The status.</param>
    /// <Exceptions>None.</Exceptions>
    Task ConnectionStateAsync(ConnectionStatus status);

    /// <summary>Sends the device's real mode (event "modeChanged").</summary>
    /// <returns>A task that finishes when the event has been handed on.</returns>
    /// <param name="mode">The mode.</param>
    /// <Exceptions>None.</Exceptions>
    Task ModeChangedAsync(DeviceMode mode);

    /// <summary>Sends the settings after a change (event "configChanged").</summary>
    /// <returns>A task that finishes when the event has been handed on.</returns>
    /// <param name="settings">The settings.</param>
    /// <Exceptions>None.</Exceptions>
    Task ConfigChangedAsync(AppSettings settings);

    /// <summary>Sends a message for the user (event "error").</summary>
    /// <returns>A task that finishes when the event has been handed on.</returns>
    /// <param name="level">How serious the message is.</param>
    /// <param name="message">A friendly message in plain words.</param>
    /// <Exceptions>None.</Exceptions>
    Task ErrorAsync(NoticeLevel level, string message);
}
