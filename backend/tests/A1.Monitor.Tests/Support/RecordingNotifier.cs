using A1.Monitor.Core.Alarms;
using A1.Monitor.Core.Device;
using A1.Monitor.Core.Live;
using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;

namespace A1.Monitor.Tests.Support;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A notifier that remembers every event, so a test can check what the UI would have received.
/// </summary>
//////////////////////////////////////////////////////////////////////////
internal sealed class RecordingNotifier : ILiveNotifier
{
    private readonly object _lock = new();
    private readonly List<Sample> _samples = new();
    private readonly List<AlarmChange> _alarms = new();
    private readonly List<ConnectionStatus> _statuses = new();
    private readonly List<DeviceMode> _modes = new();
    private readonly List<AppSettings> _configs = new();
    private readonly List<(NoticeLevel Level, string Message)> _notices = new();

    /// <summary>The samples that were sent.</summary>
    public IReadOnlyList<Sample> Samples => Snapshot(_samples);

    /// <summary>The alarm changes that were sent.</summary>
    public IReadOnlyList<AlarmChange> Alarms => Snapshot(_alarms);

    /// <summary>The connection statuses that were sent.</summary>
    public IReadOnlyList<ConnectionStatus> Statuses => Snapshot(_statuses);

    /// <summary>The mode changes that were sent.</summary>
    public IReadOnlyList<DeviceMode> Modes => Snapshot(_modes);

    /// <summary>The settings that were sent.</summary>
    public IReadOnlyList<AppSettings> Configs => Snapshot(_configs);

    /// <summary>The notices that were sent.</summary>
    public IReadOnlyList<(NoticeLevel Level, string Message)> Notices => Snapshot(_notices);

    /// <inheritdoc />
    public Task SampleAsync(Sample sample) => Add(_samples, sample);

    /// <inheritdoc />
    public Task AlarmAsync(AlarmChange change) => Add(_alarms, change);

    /// <inheritdoc />
    public Task ConnectionStateAsync(ConnectionStatus status) => Add(_statuses, status);

    /// <inheritdoc />
    public Task ModeChangedAsync(DeviceMode mode) => Add(_modes, mode);

    /// <inheritdoc />
    public Task ConfigChangedAsync(AppSettings settings) => Add(_configs, settings);

    /// <inheritdoc />
    public Task ErrorAsync(NoticeLevel level, string message) => Add(_notices, (level, message));

    private Task Add<T>(List<T> list, T item)
    {
        lock (_lock)
        {
            list.Add(item);
        }

        return Task.CompletedTask;
    }

    private IReadOnlyList<T> Snapshot<T>(List<T> list)
    {
        lock (_lock)
        {
            return list.ToList();
        }
    }
}
