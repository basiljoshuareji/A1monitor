using System.Globalization;
using A1.Monitor.Core.Models;
using A1.Monitor.Infrastructure.Protocol;

namespace A1.Monitor.Tests.Protocol;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests that every command line is built exactly as the CLI document says.
/// </summary>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class CliProtocolFormatTests
{
    private readonly CliProtocol _protocol = new();

    /// <summary>The mode commands match the CLI document.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Mode_Commands()
    {
        Assert.AreEqual("set runtimeMode", _protocol.FormatSetMode(DeviceMode.Runtime));
        Assert.AreEqual("set simulationMode", _protocol.FormatSetMode(DeviceMode.Simulation));
        Assert.AreEqual("get mode", _protocol.FormatGetMode());
    }

    /// <summary>Only Runtime and Simulation can be set, so a calibration command can never be built.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void UnknownMode_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _protocol.FormatSetMode(DeviceMode.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _protocol.FormatSetMode((DeviceMode)99));
    }

    /// <summary>Get commands always carry a unit, so the device's unit setting does not matter.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Get_Commands_CarryAUnit()
    {
        Assert.AreEqual("get temperature C", _protocol.FormatGetTemperature());
        Assert.AreEqual("get pressure mbar", _protocol.FormatGetPressure());
        Assert.AreEqual("get alarmStatus", _protocol.FormatGetAlarmStatus());
    }

    /// <summary>Set commands carry the value and the unit.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Set_Commands_CarryValueAndUnit()
    {
        Assert.AreEqual("set temperature 23 C", _protocol.FormatSetTemperature(23));
        Assert.AreEqual("set pressure 650 mbar", _protocol.FormatSetPressure(650));
    }

    /// <summary>Numbers are short, signed and rounded to six decimals.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="value">A test input; see the DataRow attributes.</param>
    /// <param name="expected">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow(23.0, "23")]
    [DataRow(23.5, "23.5")]
    [DataRow(-5.25, "-5.25")]
    [DataRow(0.0, "0")]
    [DataRow(1.0 / 3.0, "0.333333")]
    public void Numbers_AreFormattedShort(double value, string expected)
    {
        Assert.AreEqual($"set temperature {expected} C", _protocol.FormatSetTemperature(value));
    }

    /// <summary>A regional setting with a decimal comma must not change the command.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Numbers_IgnoreTheRegionalSetting()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            Assert.AreEqual("set temperature 23.5 C", _protocol.FormatSetTemperature(23.5));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>A value that is not a real number can never be sent.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void NotANumber_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _protocol.FormatSetTemperature(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _protocol.FormatSetPressure(double.PositiveInfinity));
    }

    /// <summary>Unit and buzzer commands match the CLI document.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Unit_And_Buzzer_Commands()
    {
        Assert.AreEqual("set temperatureUnit C", _protocol.FormatSetTemperatureUnit(TemperatureUnit.Celsius));
        Assert.AreEqual("set temperatureUnit F", _protocol.FormatSetTemperatureUnit(TemperatureUnit.Fahrenheit));
        Assert.AreEqual("set pressureUnit mbar", _protocol.FormatSetPressureUnit(PressureUnit.Mbar));
        Assert.AreEqual("set pressureUnit psi", _protocol.FormatSetPressureUnit(PressureUnit.Psi));
        Assert.AreEqual("set buzzer on", _protocol.FormatSetBuzzer(true));
        Assert.AreEqual("set buzzer off", _protocol.FormatSetBuzzer(false));
    }

    /// <summary>An unknown unit value is refused.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void UnknownUnit_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _protocol.FormatSetTemperatureUnit((TemperatureUnit)9));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _protocol.FormatSetPressureUnit((PressureUnit)9));
    }

    /// <summary>No built command ever contains a line break, so a second command cannot be smuggled in.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void BuiltCommands_NeverContainLineBreaks()
    {
        var commands = new[]
        {
            _protocol.FormatSetMode(DeviceMode.Simulation),
            _protocol.FormatSetTemperature(-12.345),
            _protocol.FormatSetPressure(1099.99),
            _protocol.FormatGetAlarmStatus(),
        };

        foreach (var command in commands)
        {
            Assert.IsFalse(command.Contains('\r') || command.Contains('\n'), command);
        }
    }
}
