using A1.Monitor.Core.Device;
using A1.Monitor.Core.Settings;

namespace A1.Monitor.Tests.Support;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A device whose replies are decided by the test: silent, garbled, wrong or late.
/// </summary>
/// <remarks>
/// For every command the responder returns the lines to send back. An empty
/// list means the device stays silent. The lines are raised on another thread
/// after a short delay, like a real serial port.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
internal sealed class ScriptedDevice : ISerialDevice
{
    private readonly object _lock = new();
    private readonly List<string> _commands = new();
    private bool _connected;

    /// <summary>Decides the reply lines for a command.</summary>
    public Func<string, string[]> Responder { get; set; } = _ => Array.Empty<string>();

    /// <summary>How long to wait before the reply lines are raised.</summary>
    public TimeSpan ReplyDelay { get; set; } = TimeSpan.FromMilliseconds(5);

    /// <summary>The commands that were sent, in order.</summary>
    public IReadOnlyList<string> Commands
    {
        get
        {
            lock (_lock)
            {
                return _commands.ToList();
            }
        }
    }

    /// <inheritdoc />
    public event Action<string>? LineReceived;

    /// <inheritdoc />
    public event Action<string>? ConnectionLost;

    /// <inheritdoc />
    public bool IsConnected
    {
        get
        {
            lock (_lock)
            {
                return _connected;
            }
        }
    }

    /// <summary>Raises ConnectionLost and closes the device, like a pulled cable.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="reason">The text for the event.</param>
    public void Lose(string reason)
    {
        lock (_lock)
        {
            _connected = false;
        }

        ConnectionLost?.Invoke(reason);
    }

    /// <inheritdoc />
    public Task ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            _connected = true;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task DisconnectAsync()
    {
        lock (_lock)
        {
            _connected = false;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task SendLineAsync(string line, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            if (!_connected)
            {
                throw new DeviceNotConnectedException();
            }

            _commands.Add(line);
        }

        var replies = Responder(line);
        if (replies.Length > 0)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(ReplyDelay);
                foreach (var reply in replies)
                {
                    LineReceived?.Invoke(reply);
                }
            });
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            _connected = false;
        }
    }
}
