using A1.Monitor.Core.Alarms;
using A1.Monitor.Core.Device;
using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;

namespace A1.Monitor.Core.Live;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A notifier that does nothing, for tests and for running without a UI.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public sealed class NullLiveNotifier : ILiveNotifier
{
    /// <inheritdoc />
    public Task SampleAsync(Sample sample) => Task.CompletedTask;

    /// <inheritdoc />
    public Task AlarmAsync(AlarmChange change) => Task.CompletedTask;

    /// <inheritdoc />
    public Task ConnectionStateAsync(ConnectionStatus status) => Task.CompletedTask;

    /// <inheritdoc />
    public Task ModeChangedAsync(DeviceMode mode) => Task.CompletedTask;

    /// <inheritdoc />
    public Task ConfigChangedAsync(AppSettings settings) => Task.CompletedTask;

    /// <inheritdoc />
    public Task ErrorAsync(NoticeLevel level, string message) => Task.CompletedTask;
}
