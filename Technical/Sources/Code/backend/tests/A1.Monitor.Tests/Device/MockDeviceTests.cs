using A1.Monitor.Core.Device;
using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;
using A1.Monitor.Infrastructure.Device;
using A1.Monitor.Infrastructure.Protocol;
using A1.Monitor.Tests.Support;
using Serilog;

namespace A1.Monitor.Tests.Device;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests that the MockDevice answers like the real simulator (checked on 02-Dec-2026).
/// </summary>
/// <remarks>
/// The mock runs on a manual clock, so its waves are repeatable: at 0 s the
/// temperature is 25 C and the pressure is 650 hPa; at 15 s the temperature
/// peaks at 30 C; at 22.5 s the pressure peaks at 900 hPa. Every command gets
/// exactly one reply line.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class MockDeviceTests
{
    private ManualTimeProvider _clock = null!;
    private MockDevice _device = null!;
    private List<string> _lines = null!;

    /// <summary>Creates a connected mock device on a manual clock.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestInitialize]
    public async Task Setup()
    {
        _clock = new ManualTimeProvider();
        _device = new MockDevice(new LoggerConfiguration().CreateLogger(), _clock);
        _lines = new List<string>();
        _device.LineReceived += _lines.Add;
        await _device.ConnectAsync(AppSettings.Default().Connection);
    }

    /// <summary>Releases the device.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestCleanup]
    public void Cleanup()
    {
        _device.Dispose();
    }

    /// <summary>
    /// Sends one command to the mock device and takes the reply line.
    /// </summary>
    /// <returns>The one reply line.</returns>
    /// <param name="command">The command line to send.</param>
    /// <Exceptions>AssertFailedException when the device does not answer with exactly one line.</Exceptions>
    private async Task<string> Send(string command)
    {
        _lines.Clear();
        await _device.SendLineAsync(command);
        Assert.HasCount(1, _lines, "Every command must get exactly one reply line.");
        return _lines[0];
    }

    /// <summary>The device starts disconnected, connects, and refuses a second connect.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Connect_And_Disconnect()
    {
        var device = new MockDevice(new LoggerConfiguration().CreateLogger());
        Assert.IsFalse(device.IsConnected);

        await device.ConnectAsync(AppSettings.Default().Connection);
        Assert.IsTrue(device.IsConnected);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => device.ConnectAsync(AppSettings.Default().Connection));

        await device.DisconnectAsync();
        Assert.IsFalse(device.IsConnected);
        await device.DisconnectAsync();
    }

    /// <summary>Sending while disconnected is an error.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Send_WhenNotConnected_Throws()
    {
        await _device.DisconnectAsync();

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => _device.SendLineAsync("get mode"));
    }

    /// <summary>The device starts in Runtime mode, and Simulation mode can be set and read back.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Mode_CanBeSetAndReadBack()
    {
        Assert.AreEqual("RSP RUNTIME", await Send("get mode"));
        Assert.AreEqual("ACK 0", await Send("set simulationMode"));
        Assert.AreEqual("RSP SIMULATION", await Send("get mode"));
        Assert.AreEqual("ACK 0", await Send("set runtimeMode"));
        Assert.AreEqual("RSP RUNTIME", await Send("get mode"));
    }

    /// <summary>In Runtime mode the values follow smooth waves over time.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Runtime_ValuesFollowTheWaves()
    {
        Assert.AreEqual("RSP 25.00 C", await Send("get temperature"));
        Assert.AreEqual("RSP 650.00 hPa", await Send("get pressure"));

        _clock.Advance(TimeSpan.FromSeconds(15));
        Assert.AreEqual("RSP 30.00 C", await Send("get temperature"));

        _clock.Advance(TimeSpan.FromSeconds(7.5));
        Assert.AreEqual("RSP 900.00 hPa", await Send("get pressure"));
    }

    /// <summary>Manual values are refused in Runtime mode with status 3.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task SetValue_InRuntimeMode_GivesStatus3()
    {
        Assert.AreEqual("ACK 3", await Send("set temperature 23"));
        Assert.AreEqual("ACK 3", await Send("set pressure 700"));
    }

    /// <summary>In Simulation mode the values set by the software are the values read back (FR-SIM-01).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task SetValue_InSimulationMode_IsReadBack()
    {
        await Send("set simulationMode");

        Assert.AreEqual("ACK 0", await Send("set temperature 23.5"));
        Assert.AreEqual("ACK 0", await Send("set pressure 712.25 mbar"));
        Assert.AreEqual("RSP 23.50 C", await Send("get temperature"));
        Assert.AreEqual("RSP 712.25 hPa", await Send("get pressure"));
    }

    /// <summary>Bad arguments give status 1 and change nothing.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="command">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("set temperature abc")]
    [DataRow("set temperature")]
    [DataRow("set temperature 23 K")]
    [DataRow("set temperature 23 C extra")]
    [DataRow("set temperature NaN")]
    [DataRow("set pressure 100 bar")]
    [DataRow("set temperatureUnit K")]
    [DataRow("set pressureUnit bar")]
    [DataRow("set buzzer maybe")]
    [DataRow("set runtimeMode now")]
    [DataRow("get temperature K")]
    [DataRow("get mode now")]
    public async Task BadArguments_GiveStatus1(string command)
    {
        await Send("set simulationMode");

        Assert.AreEqual("ACK 1", await Send(command));
        Assert.AreEqual("RSP 25.00 C", await Send("get temperature"));
    }

    /// <summary>Unknown commands, the threshold commands and the calibration commands give status 2.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="command">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("set nonsense 1")]
    [DataRow("set temperatureThreshold 30")]
    [DataRow("set temperatureThreshold 30 C")]
    [DataRow("set pressureThreshold 800 mbar")]
    [DataRow("set calibrationMode")]
    [DataRow("set calibrationValue")]
    [DataRow("hello")]
    [DataRow("hello world")]
    [DataRow("set")]
    [DataRow("")]
    public async Task UnknownCommands_GiveStatus2(string command)
    {
        Assert.AreEqual("ACK 2", await Send(command));
    }

    /// <summary>An unknown or incomplete get command gives "RSP ERROR", as the simulator does.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="command">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("get nonsense")]
    [DataRow("get")]
    [DataRow("get thresholds")]
    [DataRow("get Mode")]
    public async Task UnknownGet_GivesRspError(string command)
    {
        Assert.AreEqual("RSP ERROR", await Send(command));
    }

    /// <summary>Commands are case-sensitive, like the CLI document.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Commands_AreCaseSensitive()
    {
        Assert.AreEqual("ACK 2", await Send("SET runtimeMode"));
        Assert.AreEqual("ACK 2", await Send("GET mode"));
    }

    /// <summary>The temperature unit can be changed, and a unit in the command wins.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task TemperatureUnit_CanBeChanged()
    {
        Assert.AreEqual("RSP C", await Send("get temperatureUnit"));
        Assert.AreEqual("ACK 0", await Send("set temperatureUnit F"));
        Assert.AreEqual("RSP F", await Send("get temperatureUnit"));
        Assert.AreEqual("RSP 77.00 F", await Send("get temperature"));
        Assert.AreEqual("RSP 25.00 C", await Send("get temperature C"));
    }

    /// <summary>
    /// The pressure unit can be changed. As on the simulator, the default unit is shown as hPa,
    /// naming mbar in a get command shows MBAR, and "set pressureUnit mbar" reads back as hPa.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task PressureUnit_CanBeChanged()
    {
        Assert.AreEqual("RSP hPa", await Send("get pressureUnit"));
        Assert.AreEqual("ACK 0", await Send("set pressureUnit psi"));
        Assert.AreEqual("RSP PSI", await Send("get pressureUnit"));
        Assert.AreEqual("RSP 9.43 PSI", await Send("get pressure"));
        Assert.AreEqual("RSP 650.00 MBAR", await Send("get pressure mbar"));
        Assert.AreEqual("ACK 0", await Send("set pressureUnit mbar"));
        Assert.AreEqual("RSP hPa", await Send("get pressureUnit"));
    }

    /// <summary>A value that is sent in Fahrenheit is stored in Celsius.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task ValueInFahrenheit_IsConverted()
    {
        await Send("set simulationMode");

        Assert.AreEqual("ACK 0", await Send("set temperature 77 F"));
        Assert.AreEqual("RSP 25.00 C", await Send("get temperature C"));
    }

    /// <summary>
    /// Like the simulator build that was checked, "get ...Threshold" returns the current value,
    /// not a limit. The software must never rely on it.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task GetThreshold_ReturnsTheCurrentValue_LikeTheSimulator()
    {
        Assert.AreEqual("RSP 25.00 C", await Send("get temperatureThreshold"));
        Assert.AreEqual("RSP 650.00 hPa", await Send("get pressureThreshold"));
    }

    /// <summary>The device alarm flags follow the fixed window 20 to 30 C and 400 to 900 hPa, low and high.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task TemperatureAlarmFlag_FollowsTheFixedWindow()
    {
        await Send("set simulationMode");

        foreach (var (value, expected) in new[] { (25, 0), (15, 1), (19.9, 1), (20, 0), (30, 0), (31, 1), (35, 1), (25, 0) })
        {
            Assert.AreEqual("ACK 0", await Send(FormattableString.Invariant($"set temperature {value}")));
            Assert.AreEqual($"RSP TMP {expected} PRS 0 SYS_ERROR 0", await Send("get alarmStatus"), $"temperature {value}");
        }
    }

    /// <summary>The pressure flag works the same way.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task PressureAlarmFlag_FollowsTheFixedWindow()
    {
        await Send("set simulationMode");

        foreach (var (value, expected) in new[] { (650, 0), (950, 1), (350, 1), (400, 0), (900, 0), (901, 1), (650, 0) })
        {
            Assert.AreEqual("ACK 0", await Send($"set pressure {value}"));
            Assert.AreEqual($"RSP TMP 0 PRS {expected} SYS_ERROR 0", await Send("get alarmStatus"), $"pressure {value}");
        }
    }

    /// <summary>The mock sends no NOTIFY lines, like the simulator: a value out of range gets only its ACK.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task OutOfRangeValue_SendsNoNotification()
    {
        await Send("set simulationMode");

        Assert.AreEqual("ACK 0", await Send("set temperature 40"));
        Assert.IsEmpty(_lines.Skip(1));
    }

    /// <summary>The buzzer command is accepted in either case.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Buzzer_IsAccepted()
    {
        Assert.AreEqual("ACK 0", await Send("set buzzer on"));
        Assert.AreEqual("ACK 0", await Send("set buzzer OFF"));
    }

    /// <summary>A lost connection is reported, and the device is no longer connected.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void ConnectionLoss_IsReported()
    {
        string? reason = null;
        _device.ConnectionLost += text => reason = text;

        _device.SimulateConnectionLoss("cable pulled");

        Assert.AreEqual("cable pulled", reason);
        Assert.IsFalse(_device.IsConnected);
    }

    /// <summary>
    /// End to end: commands built by CliProtocol are understood by the mock, and its
    /// replies are understood by CliProtocol. This is the Phase 2 check that the mock produces samples.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Protocol_And_Mock_WorkTogether()
    {
        var protocol = new CliProtocol();

        var temperature = (ResponseMessage)protocol.Parse(await Send(protocol.FormatGetTemperature()));
        var pressure = (ResponseMessage)protocol.Parse(await Send(protocol.FormatGetPressure()));
        Assert.IsTrue(protocol.TryGetTemperatureCelsius(temperature, out var celsius));
        Assert.IsTrue(protocol.TryGetPressureMbar(pressure, out var mbar));
        Assert.AreEqual(25.0, celsius, 1e-9);
        Assert.AreEqual(650.0, mbar, 1e-9);

        var ack = (AckMessage)protocol.Parse(await Send(protocol.FormatSetMode(DeviceMode.Simulation)));
        Assert.IsTrue(ack.IsSuccess);
        var modeReply = (ResponseMessage)protocol.Parse(await Send(protocol.FormatGetMode()));
        Assert.IsTrue(protocol.TryGetMode(modeReply, out var mode));
        Assert.AreEqual(DeviceMode.Simulation, mode);

        ack = (AckMessage)protocol.Parse(await Send(protocol.FormatSetTemperature(21.75)));
        Assert.IsTrue(ack.IsSuccess);
        var readBack = (ResponseMessage)protocol.Parse(await Send(protocol.FormatGetTemperature()));
        Assert.IsTrue(protocol.TryGetTemperatureCelsius(readBack, out celsius));
        Assert.AreEqual(21.75, celsius, 1e-9);
    }
}
