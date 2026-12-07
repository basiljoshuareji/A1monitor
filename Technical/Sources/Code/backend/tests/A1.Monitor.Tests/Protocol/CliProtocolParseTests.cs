using A1.Monitor.Core.Device;
using A1.Monitor.Core.Models;
using A1.Monitor.Infrastructure.Protocol;

namespace A1.Monitor.Tests.Protocol;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests that device lines are understood, and that bad lines never throw (FR-ACQ-05).
/// </summary>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class CliProtocolParseTests
{
    private readonly CliProtocol _protocol = new();

    /// <summary>An ACK line carries its status code, and only code 0 is success.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="line">A test input; see the DataRow attributes.</param>
    /// <param name="code">A test input; see the DataRow attributes.</param>
    /// <param name="success">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("ACK 0", 0, true)]
    [DataRow("ACK 1", 1, false)]
    [DataRow("ACK 2", 2, false)]
    [DataRow("ACK 3", 3, false)]
    [DataRow("ACK 0\r", 0, true)]
    [DataRow("  ack   0  ", 0, true)]
    public void Ack_IsUnderstood(string line, int code, bool success)
    {
        var message = _protocol.Parse(line) as AckMessage;

        Assert.IsNotNull(message);
        Assert.AreEqual(code, message.StatusCode);
        Assert.AreEqual(success, message.IsSuccess);
    }

    /// <summary>An RSP line keeps its fields in order.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Response_KeepsItsFields()
    {
        var message = _protocol.Parse("RSP 25.5 C") as ResponseMessage;

        Assert.IsNotNull(message);
        CollectionAssert.AreEqual(new[] { "25.5", "C" }, message.Fields.ToArray());
    }

    /// <summary>The three notifications are understood, with flag 1 as started and 0 as ended.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="line">A test input; see the DataRow attributes.</param>
    /// <param name="subject">A test input; see the DataRow attributes.</param>
    /// <param name="flag">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("NOTIFY PRS 1", NotificationSubject.Pressure, true)]
    [DataRow("NOTIFY PRS 0", NotificationSubject.Pressure, false)]
    [DataRow("NOTIFY TMP 1", NotificationSubject.Temperature, true)]
    [DataRow("NOTIFY TMP 0", NotificationSubject.Temperature, false)]
    [DataRow("NOTIFY SYS_ERROR 1", NotificationSubject.SystemError, true)]
    [DataRow("NOTIFY SYS_ERROR 0", NotificationSubject.SystemError, false)]
    public void Notification_IsUnderstood(string line, NotificationSubject subject, bool flag)
    {
        var message = _protocol.Parse(line) as NotificationMessage;

        Assert.IsNotNull(message);
        Assert.AreEqual(subject, message.Subject);
        Assert.AreEqual(flag, message.Flag);
    }

    /// <summary>Empty, malformed and unknown lines become InvalidMessage and never throw.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="line">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("garbage")]
    [DataRow("DATA,24.8,650.0,11.0")]
    [DataRow("ACK")]
    [DataRow("ACK x")]
    [DataRow("ACK -1")]
    [DataRow("ACK 0 1")]
    [DataRow("RSP")]
    [DataRow("NOTIFY")]
    [DataRow("NOTIFY PRS")]
    [DataRow("NOTIFY PRS 2")]
    [DataRow("NOTIFY FOO 1")]
    [DataRow("NOTIFY PRS 1 extra")]
    public void BadLines_BecomeInvalidMessages(string? line)
    {
        var message = _protocol.Parse(line);

        Assert.IsInstanceOfType<InvalidMessage>(message);
    }

    /// <summary>The mode words are mapped; calibration is a known word that the software does not drive.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="line">A test input; see the DataRow attributes.</param>
    /// <param name="expectedOk">A test input; see the DataRow attributes.</param>
    /// <param name="expectedMode">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("RSP RUNTIMEMODE", true, DeviceMode.Runtime)]
    [DataRow("RSP SIMULATIONMODE", true, DeviceMode.Simulation)]
    [DataRow("RSP CALIBRATIONMODE", true, DeviceMode.Unknown)]
    [DataRow("RSP RUNTIME", true, DeviceMode.Runtime)]
    [DataRow("RSP SIMULATION", true, DeviceMode.Simulation)]
    [DataRow("RSP CALIBRATION", true, DeviceMode.Unknown)]
    [DataRow("RSP FOO", false, DeviceMode.Unknown)]
    [DataRow("RSP RUNTIMEMODE extra", false, DeviceMode.Unknown)]
    public void Mode_IsMapped(string line, bool expectedOk, DeviceMode expectedMode)
    {
        var response = (ResponseMessage)_protocol.Parse(line);

        Assert.AreEqual(expectedOk, _protocol.TryGetMode(response, out var mode));
        Assert.AreEqual(expectedMode, mode);
    }

    /// <summary>Temperature answers are read in Celsius; any other unit is refused.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="line">A test input; see the DataRow attributes.</param>
    /// <param name="expectedOk">A test input; see the DataRow attributes.</param>
    /// <param name="expected">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("RSP 25.5 C", true, 25.5)]
    [DataRow("RSP -3 C", true, -3.0)]
    [DataRow("RSP 77 F", false, 0.0)]
    [DataRow("RSP 25 K", false, 0.0)]
    [DataRow("RSP abc C", false, 0.0)]
    [DataRow("RSP NaN C", false, 0.0)]
    [DataRow("RSP 25,5 C", false, 0.0)]
    [DataRow("RSP 25", false, 0.0)]
    [DataRow("RSP 25 C extra", false, 0.0)]
    public void Temperature_IsReadInCelsius(string line, bool expectedOk, double expected)
    {
        var response = (ResponseMessage)_protocol.Parse(line);

        Assert.AreEqual(expectedOk, _protocol.TryGetTemperatureCelsius(response, out var celsius));
        if (expectedOk)
        {
            Assert.AreEqual(expected, celsius, 1e-9);
        }
    }

    /// <summary>Pressure answers are read in mbar (or hPa, the same value); any other unit is refused.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="line">A test input; see the DataRow attributes.</param>
    /// <param name="expectedOk">A test input; see the DataRow attributes.</param>
    /// <param name="expected">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("RSP 650 MBAR", true, 650.0)]
    [DataRow("RSP 650.25 mbar", true, 650.25)]
    [DataRow("RSP 650 HPA", true, 650.0)]
    [DataRow("RSP 10 PSI", false, 0.0)]
    [DataRow("RSP 650 X", false, 0.0)]
    [DataRow("RSP 650", false, 0.0)]
    [DataRow("RSP Infinity MBAR", false, 0.0)]
    public void Pressure_IsReadInMbar(string line, bool expectedOk, double expected)
    {
        var response = (ResponseMessage)_protocol.Parse(line);

        Assert.AreEqual(expectedOk, _protocol.TryGetPressureMbar(response, out var mbar));
        if (expectedOk)
        {
            Assert.AreEqual(expected, mbar, 1e-6);
        }
    }

    /// <summary>The unit of a "value unit" answer is read whatever it is, so a wrong unit can be reported by name.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="line">A test input; see the DataRow attributes.</param>
    /// <param name="expectedOk">A test input; see the DataRow attributes.</param>
    /// <param name="expectedUnit">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("RSP 77 F", true, "F")]
    [DataRow("RSP 10 PSI", true, "PSI")]
    [DataRow("RSP 25.5 C", true, "C")]
    [DataRow("RSP abc F", false, "")]
    [DataRow("RSP 25", false, "")]
    [DataRow("RSP ERROR", false, "")]
    public void ReadingUnit_IsReadForAnyUnit(string line, bool expectedOk, string expectedUnit)
    {
        var response = (ResponseMessage)_protocol.Parse(line);

        Assert.AreEqual(expectedOk, _protocol.TryGetReadingUnit(response, out var unit));
        Assert.AreEqual(expectedUnit, unit);
    }

    /// <summary>
    /// Replies copied byte for byte from the real simulator (02-Dec-2026, ending in CR CR LF)
    /// are understood. The simulator writes pressure with the unit hPa, and answers an unknown
    /// get command with "RSP ERROR".
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void RepliesFromTheRealSimulator_AreUnderstood()
    {
        var mode = (ResponseMessage)_protocol.Parse("RSP SIMULATION\r\r\n");
        var temperature = (ResponseMessage)_protocol.Parse("RSP 26.55 C\r\r\n");
        var pressure = (ResponseMessage)_protocol.Parse("RSP 400.00 hPa\r\r\n");
        var alarms = (ResponseMessage)_protocol.Parse("RSP TMP 1 PRS 0 SYS_ERROR 0\r\r\n");
        var ack = (AckMessage)_protocol.Parse("ACK 3\r\r\n");
        var error = (ResponseMessage)_protocol.Parse("RSP ERROR\r\r\n");

        Assert.IsTrue(_protocol.TryGetMode(mode, out var deviceMode));
        Assert.AreEqual(DeviceMode.Simulation, deviceMode);
        Assert.IsTrue(_protocol.TryGetTemperatureCelsius(temperature, out var celsius));
        Assert.AreEqual(26.55, celsius, 1e-9);
        Assert.IsTrue(_protocol.TryGetPressureMbar(pressure, out var mbar));
        Assert.AreEqual(400.0, mbar, 1e-9);
        Assert.IsTrue(_protocol.TryGetAlarmStatus(alarms, out var status));
        Assert.AreEqual(new AlarmStatus(true, false, false), status);
        Assert.AreEqual(3, ack.StatusCode);
        Assert.IsFalse(_protocol.TryGetMode(error, out _));
        Assert.IsFalse(_protocol.TryGetTemperatureCelsius(error, out _));
    }

    /// <summary>The alarm status answer gives the three flags.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void AlarmStatus_IsRead()
    {
        var response = (ResponseMessage)_protocol.Parse("RSP TMP 1 PRS 0 SYS_ERROR 1");

        Assert.IsTrue(_protocol.TryGetAlarmStatus(response, out var status));
        Assert.AreEqual(new AlarmStatus(true, false, true), status);
    }

    /// <summary>A wrongly ordered, short or non-binary alarm status answer is refused.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="line">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("RSP PRS 0 TMP 1 SYS_ERROR 0")]
    [DataRow("RSP TMP 1 PRS 0")]
    [DataRow("RSP TMP 2 PRS 0 SYS_ERROR 0")]
    [DataRow("RSP TMP 1 PRS 0 SYS_ERROR 0 extra")]
    public void BadAlarmStatus_IsRefused(string line)
    {
        var response = (ResponseMessage)_protocol.Parse(line);

        Assert.IsFalse(_protocol.TryGetAlarmStatus(response, out _));
    }
}
