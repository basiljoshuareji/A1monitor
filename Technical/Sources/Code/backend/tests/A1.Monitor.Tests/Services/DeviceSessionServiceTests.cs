using A1.Monitor.Core.Device;
using A1.Monitor.Core.Errors;
using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;
using A1.Monitor.Infrastructure.Device;
using A1.Monitor.Infrastructure.Protocol;
using A1.Monitor.Infrastructure.Services;
using A1.Monitor.Tests.Support;
using Serilog;

namespace A1.Monitor.Tests.Services;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for connecting, the mode, simulation input and reading values, with the mock
/// device and with devices that misbehave (FR-CONN-03, FR-CONN-05, FR-MODE-01, FR-MODE-02, FR-SIM-01).
/// </summary>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class DeviceSessionServiceTests
{
    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();
    private static readonly TimeSpan ShortTimeout = TimeSpan.FromMilliseconds(150);

    private FakeSettingsStore _store = null!;
    private SettingsService _settings = null!;
    private RecordingNotifier _notifier = null!;
    private CliProtocol _protocol = null!;

    /// <summary>Creates fresh settings, notifier and protocol.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestInitialize]
    public void Setup()
    {
        _store = new FakeSettingsStore();
        _settings = new SettingsService(_store, Logger);
        _notifier = new RecordingNotifier();
        _protocol = new CliProtocol();
    }

    /// <summary>
    /// Makes a device session on a new mock device that uses a manual clock.
    /// </summary>
    /// <returns>The session and the mock device that it uses.</returns>
    /// <Exceptions>None.</Exceptions>
    private (DeviceSessionService Session, MockDevice Device) CreateWithMock()
    {
        var device = new MockDevice(Logger, new ManualTimeProvider());
        return (new DeviceSessionService(device, _protocol, _settings, _notifier, Logger, ShortTimeout), device);
    }

    /// <summary>
    /// Makes a device session on a scripted device, so the test decides what the device answers.
    /// </summary>
    /// <returns>The new session.</returns>
    /// <param name="device">The scripted device that the session uses.</param>
    /// <Exceptions>None.</Exceptions>
    private DeviceSessionService CreateWithScripted(ScriptedDevice device)
    {
        return new DeviceSessionService(device, _protocol, _settings, _notifier, Logger, ShortTimeout);
    }

    /// <summary>
    /// Gives the replies of a scripted device that answers like a healthy simulator in Runtime mode.
    /// Any other command is acknowledged with code 0.
    /// </summary>
    /// <returns>The reply lines for the command.</returns>
    /// <param name="command">The command line that the device received.</param>
    /// <Exceptions>None.</Exceptions>
    private static string[] Healthy(string command) => command switch
    {
        "get mode" => new[] { "RSP RUNTIME" },
        "get temperature C" => new[] { "RSP 26.55 C" },
        "get pressure mbar" => new[] { "RSP 400.00 MBAR" },
        _ => new[] { "ACK 0" },
    };

    /// <summary>A device that is still in Simulation mode from an earlier session is switched to Runtime on connect.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Connect_WhenTheDeviceIsInSimulation_SwitchesItToRuntime()
    {
        var device = new ScriptedDevice { Responder = command => command == "get mode" ? new[] { "RSP SIMULATION" } : Healthy(command) };
        var session = CreateWithScripted(device);

        await session.ConnectAsync(new ConnectionSettings { PortName = "COM15" });

        CollectionAssert.AreEqual(new[] { "get mode", "set runtimeMode" }, device.Commands.ToArray());
        Assert.AreEqual(DeviceMode.Runtime, session.Status.Mode);
        CollectionAssert.AreEqual(new[] { DeviceMode.Runtime }, _notifier.Modes.ToArray());
        Assert.AreEqual(DeviceMode.Runtime, _store.Saved!.Mode);
        Assert.IsNull(session.HeldSimulation);
    }

    /// <summary>A device that already runs in Runtime mode gets no extra set command on connect.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Connect_WhenTheDeviceIsInRuntime_SendsNoSetCommand()
    {
        var device = new ScriptedDevice { Responder = Healthy };
        var session = CreateWithScripted(device);

        await session.ConnectAsync(new ConnectionSettings { PortName = "COM15" });

        CollectionAssert.AreEqual(new[] { "get mode" }, device.Commands.ToArray());
        Assert.AreEqual(DeviceMode.Runtime, session.Status.Mode);
    }

    /// <summary>If the device refuses to switch to Runtime, the connect fails, the port is closed and nothing is remembered.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Connect_WhenTheSwitchToRuntimeFails_ClosesThePort()
    {
        var device = new ScriptedDevice
        {
            Responder = command => command switch
            {
                "get mode" => new[] { "RSP SIMULATION" },
                "set runtimeMode" => new[] { "ACK 3" },
                _ => Healthy(command),
            },
        };
        var session = CreateWithScripted(device);

        await Assert.ThrowsExactlyAsync<DeviceRejectedException>(() => session.ConnectAsync(new ConnectionSettings { PortName = "COM15" }));

        Assert.AreEqual(ConnectionState.Error, session.Status.State);
        Assert.IsFalse(device.IsConnected);
        Assert.AreEqual(0, _store.SaveCount);
    }

    /// <summary>Connecting opens the device, reads its real mode, reports the status and remembers the settings.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Connect_ReadsTheDevicesRealMode()
    {
        var (session, _) = CreateWithMock();

        await session.ConnectAsync(new ConnectionSettings { PortName = "COM15", BaudRate = 9600 });

        Assert.AreEqual(ConnectionState.Connected, session.Status.State);
        Assert.AreEqual(DeviceMode.Runtime, session.Status.Mode);
        Assert.AreEqual("COM15", session.Status.PortName);
        CollectionAssert.AreEqual(
            new[] { ConnectionState.Connecting, ConnectionState.Connected },
            _notifier.Statuses.Select(s => s.State).ToArray());
        CollectionAssert.AreEqual(new[] { DeviceMode.Runtime }, _notifier.Modes.ToArray());
        Assert.AreEqual("COM15", _store.Saved!.Connection.PortName);
        Assert.AreEqual(DeviceMode.Runtime, _store.Saved.Mode);
    }

    /// <summary>
    /// The serial traffic is in the log (FR-LOG-03): the repeated polls at Debug level (so the file
    /// does not fill up), every other command and its reply at Information level.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task SerialTraffic_PollsAreDebug_OtherCommandsAreInformation()
    {
        var (logger, sink) = CapturingSink.Create();
        var device = new MockDevice(logger, new ManualTimeProvider());
        var session = new DeviceSessionService(device, _protocol, _settings, _notifier, logger, ShortTimeout);
        await session.ConnectAsync(null);

        await session.ReadValuesAsync();
        await session.SetModeAsync(DeviceMode.Simulation);

        Assert.IsNotEmpty(sink.Find(Serilog.Events.LogEventLevel.Debug, "Command: get temperature"));
        Assert.IsNotEmpty(sink.Find(Serilog.Events.LogEventLevel.Debug, "Reply: RSP"));
        Assert.IsEmpty(sink.Find(Serilog.Events.LogEventLevel.Information, "Command: get temperature"));
        Assert.IsEmpty(sink.Find(Serilog.Events.LogEventLevel.Information, "Command: get pressure"));
        Assert.IsNotEmpty(sink.Find(Serilog.Events.LogEventLevel.Information, "Command: get mode"));
        Assert.IsNotEmpty(sink.Find(Serilog.Events.LogEventLevel.Information, "Command: set simulationMode"));
    }

    /// <summary>With no parameters given, the saved ones are used.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Connect_WithoutParameters_UsesTheSavedOnes()
    {
        _settings.UpdateConnection(new ConnectionSettings { PortName = "COM9", BaudRate = 19200 });
        var (session, _) = CreateWithMock();

        await session.ConnectAsync(null);

        Assert.AreEqual("COM9", session.Status.PortName);
    }

    /// <summary>A second connect is refused with a friendly message.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Connect_WhenAlreadyConnected_IsRefused()
    {
        var (session, _) = CreateWithMock();
        await session.ConnectAsync(null);

        var error = await Assert.ThrowsExactlyAsync<DeviceException>(() => session.ConnectAsync(null));

        Assert.AreEqual("The device is already connected.", error.Message);
        Assert.AreEqual(ConnectionState.Connected, session.Status.State);
    }

    /// <summary>Bad serial parameters are refused before anything is opened.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Connect_WithBadParameters_IsRefused()
    {
        var (session, device) = CreateWithMock();

        await Assert.ThrowsExactlyAsync<RequestValidationException>(() => session.ConnectAsync(new ConnectionSettings { BaudRate = 0 }));

        Assert.IsFalse(device.IsConnected);
        Assert.AreEqual(ConnectionState.Disconnected, session.Status.State);
    }

    /// <summary>A device that does not answer gives a timeout, an Error status, a closed port and nothing remembered.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Connect_ToASilentDevice_TimesOut()
    {
        var device = new ScriptedDevice();
        var session = CreateWithScripted(device);

        var error = await Assert.ThrowsExactlyAsync<DeviceTimeoutException>(() => session.ConnectAsync(new ConnectionSettings { PortName = "COM15" }));

        StringAssert.Contains(error.Message, "did not answer");
        Assert.AreEqual(ConnectionState.Error, session.Status.State);
        Assert.IsNotNull(session.Status.Message);
        Assert.IsFalse(device.IsConnected);
        Assert.AreEqual(0, _store.SaveCount);
    }

    /// <summary>After a failed connect the user can connect again.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Connect_CanBeRetriedAfterAnError()
    {
        var device = new ScriptedDevice();
        var session = CreateWithScripted(device);
        await Assert.ThrowsExactlyAsync<DeviceTimeoutException>(() => session.ConnectAsync(null));

        device.Responder = Healthy;
        await session.ConnectAsync(null);

        Assert.AreEqual(ConnectionState.Connected, session.Status.State);
    }

    /// <summary>Reading gives the temperature in Celsius and the pressure in mbar.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task ReadValues_GivesCelsiusAndMbar()
    {
        var (session, _) = CreateWithMock();
        await session.ConnectAsync(null);

        var (temperature, pressure) = await session.ReadValuesAsync();

        Assert.AreEqual(25.0, temperature, 1e-9);
        Assert.AreEqual(650.0, pressure, 1e-9);
    }

    /// <summary>The simulator's own spelling (hPa, MBAR) is understood.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task ReadValues_UnderstandsTheSimulatorsReplies()
    {
        var device = new ScriptedDevice { Responder = Healthy };
        var session = CreateWithScripted(device);
        await session.ConnectAsync(null);

        var (temperature, pressure) = await session.ReadValuesAsync();

        Assert.AreEqual(26.55, temperature, 1e-9);
        Assert.AreEqual(400.0, pressure, 1e-9);
        CollectionAssert.AreEqual(new[] { "get mode", "get temperature C", "get pressure mbar" }, device.Commands.ToArray());
    }

    /// <summary>Reading while disconnected is a friendly error.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task ReadValues_WhenNotConnected_Throws()
    {
        var (session, _) = CreateWithMock();

        await Assert.ThrowsExactlyAsync<DeviceNotConnectedException>(() => session.ReadValuesAsync());
    }

    /// <summary>A device that stops answering gives a timeout that names no stack trace and keeps the connection state.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task ReadValues_WhenTheDeviceGoesSilent_TimesOut()
    {
        var device = new ScriptedDevice { Responder = Healthy };
        var session = CreateWithScripted(device);
        await session.ConnectAsync(null);
        device.Responder = _ => Array.Empty<string>();

        await Assert.ThrowsExactlyAsync<DeviceTimeoutException>(() => session.ReadValuesAsync());

        Assert.AreEqual(ConnectionState.Connected, session.Status.State);
    }

    /// <summary>A garbled line before the real reply is dropped and the reading still works (FR-ACQ-05).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task GarbageBeforeTheReply_IsDropped()
    {
        var device = new ScriptedDevice { Responder = Healthy };
        var session = CreateWithScripted(device);
        await session.ConnectAsync(null);
        device.Responder = command => command switch
        {
            "get temperature C" => new[] { "@@garbage@@", "RSP 21.00 C" },
            "get pressure mbar" => new[] { "RSP 700.00 hPa" },
            _ => new[] { "ACK 0" },
        };

        var (temperature, pressure) = await session.ReadValuesAsync();

        Assert.AreEqual(21.0, temperature, 1e-9);
        Assert.AreEqual(700.0, pressure, 1e-9);
    }

    /// <summary>"RSP ERROR" and other replies that make no sense are a protocol error, not a crash.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="reply">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("RSP ERROR")]
    [DataRow("RSP abc C")]
    [DataRow("RSP 25.0")]
    public async Task ARepliesThatMakesNoSense_IsAProtocolError(string reply)
    {
        var device = new ScriptedDevice { Responder = Healthy };
        var session = CreateWithScripted(device);
        await session.ConnectAsync(null);
        device.Responder = _ => new[] { reply };

        var error = await Assert.ThrowsExactlyAsync<DeviceProtocolException>(() => session.ReadValuesAsync());

        Assert.AreEqual(reply, error.Reply);
    }

    /// <summary>A reading in a unit other than C or mbar is a unit error that names both units, not a general protocol error.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="command">A test input; see the DataRow attributes.</param>
    /// <param name="reply">A test input; see the DataRow attributes.</param>
    /// <param name="quantity">A test input; see the DataRow attributes.</param>
    /// <param name="received">A test input; see the DataRow attributes.</param>
    /// <param name="expected">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("get temperature C", "RSP 77.00 F", "temperature", "F", "C")]
    [DataRow("get pressure mbar", "RSP 5.80 PSI", "pressure", "PSI", "mbar")]
    public async Task AReadingInAnotherUnit_IsAUnitError(string command, string reply, string quantity, string received, string expected)
    {
        var device = new ScriptedDevice { Responder = Healthy };
        var session = CreateWithScripted(device);
        await session.ConnectAsync(null);
        device.Responder = sent => sent == command ? new[] { reply } : Healthy(sent);

        var error = await Assert.ThrowsExactlyAsync<DeviceUnitException>(() => session.ReadValuesAsync());

        Assert.AreEqual(quantity, error.Quantity);
        Assert.AreEqual(received, error.ReceivedUnit);
        Assert.AreEqual(expected, error.ExpectedUnit);
        Assert.AreEqual(reply, error.Reply);
        StringAssert.Contains(error.Message, $"in {received}, but the software accepts only {expected}");
    }

    /// <summary>An ACK in place of a value is reported as a refusal with its status code.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task AnAckInsteadOfAValue_IsARefusal()
    {
        var device = new ScriptedDevice { Responder = Healthy };
        var session = CreateWithScripted(device);
        await session.ConnectAsync(null);
        device.Responder = _ => new[] { "ACK 2" };

        var error = await Assert.ThrowsExactlyAsync<DeviceRejectedException>(() => session.ReadValuesAsync());

        Assert.AreEqual(2, error.StatusCode);
    }

    /// <summary>A reply with no command waiting is dropped and does not disturb the next exchange.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task AStrayReply_DoesNotDisturbTheNextCommand()
    {
        var device = new ScriptedDevice { Responder = Healthy };
        var session = CreateWithScripted(device);
        await session.ConnectAsync(null);
        await Task.Delay(50);

        var (temperature, _) = await session.ReadValuesAsync();

        Assert.AreEqual(26.55, temperature, 1e-9);
    }

    /// <summary>Changing the mode asks the device, reads the mode back, and tells the UI.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task SetMode_IsConfirmedByTheDevice()
    {
        var (session, _) = CreateWithMock();
        await session.ConnectAsync(null);

        await session.SetModeAsync(DeviceMode.Simulation);

        Assert.AreEqual(DeviceMode.Simulation, session.Status.Mode);
        Assert.AreEqual(DeviceMode.Simulation, _notifier.Modes.Last());
        Assert.AreEqual(DeviceMode.Simulation, _store.Saved!.Mode);
        await session.SetModeAsync(DeviceMode.Runtime);
        Assert.AreEqual(DeviceMode.Runtime, session.Status.Mode);
    }

    /// <summary>Only Runtime and Simulation can be set, so calibration can never be requested.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="mode">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow(DeviceMode.Unknown)]
    [DataRow((DeviceMode)99)]
    public async Task SetMode_OtherModes_AreRefused(DeviceMode mode)
    {
        var (session, _) = CreateWithMock();
        await session.ConnectAsync(null);

        await Assert.ThrowsExactlyAsync<RequestValidationException>(() => session.SetModeAsync(mode));
    }

    /// <summary>Changing the mode while disconnected is a friendly error.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task SetMode_WhenNotConnected_Throws()
    {
        var (session, _) = CreateWithMock();

        await Assert.ThrowsExactlyAsync<DeviceNotConnectedException>(() => session.SetModeAsync(DeviceMode.Simulation));
    }

    /// <summary>If the device refuses the mode, the old mode stays and the refusal is reported.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task SetMode_WhenTheDeviceRefuses_KeepsTheOldMode()
    {
        var device = new ScriptedDevice { Responder = Healthy };
        var session = CreateWithScripted(device);
        await session.ConnectAsync(null);
        device.Responder = command => command.StartsWith("set", StringComparison.Ordinal) ? new[] { "ACK 3" } : Healthy(command);

        var error = await Assert.ThrowsExactlyAsync<DeviceRejectedException>(() => session.SetModeAsync(DeviceMode.Simulation));

        Assert.AreEqual(3, error.StatusCode);
        Assert.AreEqual("That is not possible in the current mode of the device.", error.Message);
        Assert.AreEqual(DeviceMode.Runtime, session.Status.Mode);
    }

    /// <summary>In Simulation mode the manual values reach the device and are read back from it (FR-SIM-01).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task SimulationInput_IsReadBack()
    {
        var (session, _) = CreateWithMock();
        await session.ConnectAsync(null);
        await session.SetModeAsync(DeviceMode.Simulation);

        await session.SendSimulationInputAsync(31.5, 720.25);
        var (temperature, pressure) = await session.ReadValuesAsync();

        Assert.AreEqual(31.5, temperature, 1e-9);
        Assert.AreEqual(720.25, pressure, 1e-9);
    }

    /// <summary>In Runtime mode manual input is refused with status 3, and nothing is sent to the device.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task SimulationInput_InRuntimeMode_IsRefused()
    {
        var device = new ScriptedDevice { Responder = Healthy };
        var session = CreateWithScripted(device);
        await session.ConnectAsync(null);

        var error = await Assert.ThrowsExactlyAsync<DeviceRejectedException>(() => session.SendSimulationInputAsync(25, 650));

        Assert.AreEqual(3, error.StatusCode);
        Assert.IsFalse(device.Commands.Any(c => c.StartsWith("set temperature", StringComparison.Ordinal)));
    }

    /// <summary>Values outside the sensor range are refused with one message each (FR-SIM-02).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task SimulationInput_OutOfRange_IsRefused()
    {
        var (session, _) = CreateWithMock();
        await session.ConnectAsync(null);
        await session.SetModeAsync(DeviceMode.Simulation);

        var error = await Assert.ThrowsExactlyAsync<RequestValidationException>(() => session.SendSimulationInputAsync(500, 50));

        Assert.HasCount(2, error.Errors);
    }

    /// <summary>The accepted manual values are held, and a new send replaces them (FR-SIM-01).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task SimulationInput_IsHeldAndReplaced()
    {
        var (session, _) = CreateWithMock();
        await session.ConnectAsync(null);
        await session.SetModeAsync(DeviceMode.Simulation);
        Assert.IsNull(session.HeldSimulation);

        await session.SendSimulationInputAsync(31.5, 720.25);
        Assert.AreEqual(new SimulationValues(31.5, 720.25), session.HeldSimulation);

        await session.SendSimulationInputAsync(20, 900);
        Assert.AreEqual(new SimulationValues(20, 900), session.HeldSimulation);
    }

    /// <summary>A refused send keeps the value that was held before.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task ARefusedSimulationInput_KeepsTheHeldValues()
    {
        var (session, _) = CreateWithMock();
        await session.ConnectAsync(null);
        await session.SetModeAsync(DeviceMode.Simulation);
        await session.SendSimulationInputAsync(31.5, 720.25);

        await Assert.ThrowsExactlyAsync<RequestValidationException>(() => session.SendSimulationInputAsync(500, 50));

        Assert.AreEqual(new SimulationValues(31.5, 720.25), session.HeldSimulation);
    }

    /// <summary>Switching back to Runtime mode releases the held values, and they are not back after Simulation is chosen again.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task SwitchingToRuntime_ReleasesTheHeldValues()
    {
        var (session, _) = CreateWithMock();
        await session.ConnectAsync(null);
        await session.SetModeAsync(DeviceMode.Simulation);
        await session.SendSimulationInputAsync(31.5, 720.25);

        await session.SetModeAsync(DeviceMode.Runtime);
        Assert.IsNull(session.HeldSimulation);

        await session.SetModeAsync(DeviceMode.Simulation);
        Assert.IsNull(session.HeldSimulation);
    }

    /// <summary>A disconnect and a new connection release the held values.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task DisconnectAndReconnect_ReleaseTheHeldValues()
    {
        var (session, _) = CreateWithMock();
        await session.ConnectAsync(null);
        await session.SetModeAsync(DeviceMode.Simulation);
        await session.SendSimulationInputAsync(31.5, 720.25);

        await session.DisconnectAsync();
        Assert.IsNull(session.HeldSimulation);

        await session.ConnectAsync(null);
        Assert.IsNull(session.HeldSimulation);
    }

    /// <summary>Disconnecting releases the device, reports it, and runs the Disconnected handlers first.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Disconnect_ReleasesTheDeviceAndRaisesTheEvent()
    {
        var (session, device) = CreateWithMock();
        await session.ConnectAsync(null);
        var raised = 0;
        session.Disconnected += () =>
        {
            raised++;
            return Task.CompletedTask;
        };

        await session.DisconnectAsync();

        Assert.IsFalse(device.IsConnected);
        Assert.AreEqual(ConnectionState.Disconnected, session.Status.State);
        Assert.AreEqual(ConnectionState.Disconnected, _notifier.Statuses.Last().State);
        Assert.AreEqual(1, raised);
    }

    /// <summary>A device that stopped answering keeps the connection open, but the status says that it does not answer, and the handlers run once.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task MarkDeviceSilent_KeepsTheConnectionButSaysTheDeviceDoesNotAnswer()
    {
        var (session, device) = CreateWithMock();
        await session.ConnectAsync(null);
        var raised = 0;
        session.DeviceStoppedAnswering += () =>
        {
            raised++;
            return Task.CompletedTask;
        };

        await session.MarkDeviceSilentAsync();
        await session.MarkDeviceSilentAsync();

        Assert.IsTrue(device.IsConnected, "The port stays open.");
        Assert.AreEqual(ConnectionState.Connected, session.Status.State);
        Assert.IsFalse(session.Status.DeviceAnswering);
        Assert.AreEqual(DeviceMode.Unknown, session.Status.Mode);
        StringAssert.Contains(session.Status.Message, "not answering");
        Assert.IsFalse(_notifier.Statuses.Last().DeviceAnswering);
        Assert.AreEqual(1, raised, "The second call finds the device already marked.");
    }

    /// <summary>A disconnect or a lost connection that came first is never overwritten by "connected, not answering", and the handlers do not run.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task MarkDeviceSilent_AfterADisconnectOrALostConnection_KeepsThatStatus()
    {
        var device = new ScriptedDevice { Responder = Healthy };
        var session = CreateWithScripted(device);
        var raised = 0;
        session.DeviceStoppedAnswering += () =>
        {
            raised++;
            return Task.CompletedTask;
        };
        await session.ConnectAsync(new ConnectionSettings { PortName = "COM15" });
        await session.DisconnectAsync();

        await session.MarkDeviceSilentAsync();

        Assert.AreEqual(ConnectionState.Disconnected, session.Status.State);
        Assert.IsTrue(session.Status.DeviceAnswering);

        await session.ConnectAsync(new ConnectionSettings { PortName = "COM15" });
        device.Lose("test");

        await session.MarkDeviceSilentAsync();

        Assert.AreEqual(ConnectionState.Error, session.Status.State);
        Assert.AreEqual(0, raised);
    }

    /// <summary>Marking a device that is not connected does nothing.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task MarkDeviceSilent_WhenNotConnected_DoesNothing()
    {
        var (session, _) = CreateWithMock();

        await session.MarkDeviceSilentAsync();

        Assert.AreEqual(ConnectionState.Disconnected, session.Status.State);
        Assert.IsTrue(session.Status.DeviceAnswering);
        Assert.IsEmpty(_notifier.Statuses);
    }

    /// <summary>While the device does not answer, a mode change is refused at once and nothing is sent.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task WhileTheDeviceIsSilent_ModeChangesAreRefused()
    {
        var device = new ScriptedDevice { Responder = Healthy };
        var session = CreateWithScripted(device);
        await session.ConnectAsync(new ConnectionSettings { PortName = "COM15" });
        await session.MarkDeviceSilentAsync();
        var sent = device.Commands.Count;

        await Assert.ThrowsExactlyAsync<DeviceException>(() => session.SetModeAsync(DeviceMode.Simulation));

        Assert.HasCount(sent, device.Commands);
    }

    /// <summary>A silent device that answers again is taken up again: Runtime mode, status answering, browsers told. While it is still silent nothing changes.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task TryRestoreDevice_TakesUpTheConnectionWhenTheDeviceAnswersAgain()
    {
        var silent = false;
        var device = new ScriptedDevice { Responder = command => silent ? Array.Empty<string>() : (command == "get mode" ? new[] { "RSP SIMULATION" } : Healthy(command)) };
        var session = CreateWithScripted(device);
        await session.ConnectAsync(new ConnectionSettings { PortName = "COM15" });
        silent = true;
        await session.MarkDeviceSilentAsync();

        Assert.IsFalse(await session.TryRestoreDeviceAsync(), "Still silent.");
        Assert.IsFalse(session.Status.DeviceAnswering);

        silent = false;
        Assert.IsTrue(await session.TryRestoreDeviceAsync());

        Assert.AreEqual(ConnectionState.Connected, session.Status.State);
        Assert.IsTrue(session.Status.DeviceAnswering);
        Assert.AreEqual(DeviceMode.Runtime, session.Status.Mode, "A device that came back in Simulation mode is set to Runtime.");
        Assert.IsTrue(_notifier.Statuses.Last().DeviceAnswering);
        Assert.AreEqual(DeviceMode.Runtime, _notifier.Modes.Last());
        Assert.AreEqual(DeviceMode.Runtime, _store.Saved!.Mode);
        Assert.IsTrue(await session.TryRestoreDeviceAsync(), "Nothing to restore when the device answers.");
    }

    /// <summary>Disconnecting twice, or when never connected, is harmless.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Disconnect_WhenNotConnected_IsHarmless()
    {
        var (session, _) = CreateWithMock();
        var raised = 0;
        session.Disconnected += () =>
        {
            raised++;
            return Task.CompletedTask;
        };

        await session.DisconnectAsync();
        await session.ConnectAsync(null);
        await session.DisconnectAsync();
        await session.DisconnectAsync();

        Assert.AreEqual(1, raised);
    }

    /// <summary>A lost connection during a command fails that command with a friendly message and does not crash.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task ALostConnection_FailsTheCommandPolitely()
    {
        var device = new ScriptedDevice { Responder = Healthy };
        var session = CreateWithScripted(device);
        await session.ConnectAsync(null);
        var disconnected = new TaskCompletionSource();
        session.Disconnected += () =>
        {
            disconnected.TrySetResult();
            return Task.CompletedTask;
        };
        device.Responder = command =>
        {
            _ = Task.Run(() => device.Lose("cable pulled"));
            return Array.Empty<string>();
        };

        var error = await Assert.ThrowsExactlyAsync<DeviceException>(() => session.ReadValuesAsync());
        await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(2));

        StringAssert.Contains(error.Message, "lost");
        Assert.AreEqual(ConnectionState.Error, session.Status.State);
        StringAssert.Contains(session.Status.Message!, "lost");
        Assert.AreEqual(ConnectionState.Error, _notifier.Statuses.Last().State);
    }

    /// <summary>
    /// Many callers at once never interleave: every temperature command is followed by its own
    /// pressure command, because only one command is in flight at a time.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task ParallelReads_AreSerialised()
    {
        var device = new ScriptedDevice { Responder = Healthy, ReplyDelay = TimeSpan.FromMilliseconds(10) };
        var session = new DeviceSessionService(device, _protocol, _settings, _notifier, Logger, TimeSpan.FromSeconds(2));
        await session.ConnectAsync(null);

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => session.ReadValuesAsync()));

        Assert.IsTrue(results.All(r => Math.Abs(r.Temperature - 26.55) < 1e-9 && Math.Abs(r.Pressure - 400.0) < 1e-9));
        var commands = device.Commands.Skip(1).ToArray();
        Assert.HasCount(16, commands);
        for (var i = 0; i < commands.Length; i += 2)
        {
            Assert.AreEqual("get temperature C", commands[i]);
            Assert.AreEqual("get pressure mbar", commands[i + 1]);
        }
    }

    /// <summary>NOTIFY lines are ignored: alarms are decided in the backend only.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task NotifyLines_AreIgnored()
    {
        var device = new ScriptedDevice { Responder = Healthy };
        var session = CreateWithScripted(device);
        await session.ConnectAsync(null);
        device.Responder = command => command == "get temperature C"
            ? new[] { "NOTIFY TMP 1", "RSP 60.00 C" }
            : Healthy(command);

        var (temperature, _) = await session.ReadValuesAsync();

        Assert.AreEqual(60.0, temperature, 1e-9);
    }
}
