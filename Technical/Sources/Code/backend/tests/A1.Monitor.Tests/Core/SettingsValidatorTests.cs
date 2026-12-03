using A1.Monitor.Core.Settings;

namespace A1.Monitor.Tests.Core;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for settings validation (FR-THR-03, FR-ACQ-03, FR-SIM-02, NFR-REL-03).
/// </summary>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class SettingsValidatorTests
{
    /// <summary>The default settings pass.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Defaults_AreValid()
    {
        Assert.IsTrue(SettingsValidator.Validate(AppSettings.Default()).IsValid);
    }

    /// <summary>Only 1 to 5 seconds are accepted for the acquisition rate.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="seconds">A test input; see the DataRow attributes.</param>
    /// <param name="expectedValid">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow(1, true)]
    [DataRow(3, true)]
    [DataRow(5, true)]
    [DataRow(0, false)]
    [DataRow(6, false)]
    [DataRow(-1, false)]
    public void AcquisitionRate_MustBeOneToFiveSeconds(int seconds, bool expectedValid)
    {
        Assert.AreEqual(expectedValid, SettingsValidator.ValidateAcquisitionRate(seconds).IsValid);
    }

    /// <summary>A low limit that is not below the high limit is refused with a plain message.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="low">A test input; see the DataRow attributes.</param>
    /// <param name="high">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow(40.0, 20.0)]
    [DataRow(30.0, 30.0)]
    public void Temperature_LowMustBeBelowHigh(double low, double high)
    {
        var result = SettingsValidator.ValidateTemperatureLimits(low, high);

        Assert.IsFalse(result.IsValid);
        Assert.AreEqual("The low temperature limit must be lower than the high temperature limit.", result.Errors[0]);
    }

    /// <summary>Limits outside the sensor range are refused.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="low">A test input; see the DataRow attributes.</param>
    /// <param name="high">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow(-60.0, 40.0)]
    [DataRow(10.0, 151.0)]
    public void Temperature_MustBeInsideTheSensorRange(double low, double high)
    {
        Assert.IsFalse(SettingsValidator.ValidateTemperatureLimits(low, high).IsValid);
    }

    /// <summary>Pressure limits follow the same rules with the BMP280 range.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="low">A test input; see the DataRow attributes.</param>
    /// <param name="high">A test input; see the DataRow attributes.</param>
    /// <param name="expectedValid">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow(300.0, 1100.0, true)]
    [DataRow(400.0, 900.0, true)]
    [DataRow(200.0, 900.0, false)]
    [DataRow(400.0, 1200.0, false)]
    [DataRow(900.0, 400.0, false)]
    public void Pressure_Rules(double low, double high, bool expectedValid)
    {
        Assert.AreEqual(expectedValid, SettingsValidator.ValidatePressureLimits(low, high).IsValid);
    }

    /// <summary>A value that is not a real number is refused.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void NotANumber_IsRefused()
    {
        Assert.IsFalse(SettingsValidator.ValidateTemperatureLimits(double.NaN, 40).IsValid);
        Assert.IsFalse(SettingsValidator.ValidatePressureLimits(400, double.PositiveInfinity).IsValid);
        Assert.IsFalse(SettingsValidator.ValidateSimulationTemperature(double.NaN).IsValid);
    }

    /// <summary>Manual Simulation values are checked against the sensor range.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void SimulationInput_MustBeInsideTheSensorRange()
    {
        Assert.IsTrue(SettingsValidator.ValidateSimulationTemperature(23.5).IsValid);
        Assert.IsFalse(SettingsValidator.ValidateSimulationTemperature(500).IsValid);
        Assert.IsTrue(SettingsValidator.ValidateSimulationPressure(650).IsValid);
        Assert.IsFalse(SettingsValidator.ValidateSimulationPressure(50).IsValid);
    }

    /// <summary>Each graph window must be 30 minutes, 1 hour or 3 hours.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="minutes">A test input; see the DataRow attributes.</param>
    /// <param name="expectedValid">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow(30, true)]
    [DataRow(60, true)]
    [DataRow(180, true)]
    [DataRow(90, false)]
    [DataRow(120, false)]
    [DataRow(0, false)]
    [DataRow(360, false)]
    [DataRow(720, false)]
    public void GraphWindow_MustBeOneOfTheOptions(int minutes, bool expectedValid)
    {
        var temperature = AppSettings.Default();
        temperature.Display.TemperatureWindowMinutes = minutes;
        var pressure = AppSettings.Default();
        pressure.Display.PressureWindowMinutes = minutes;

        Assert.AreEqual(expectedValid, SettingsValidator.Validate(temperature).IsValid);
        Assert.AreEqual(expectedValid, SettingsValidator.Validate(pressure).IsValid);
    }

    /// <summary>Bad serial parameters are refused.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void SerialParameters_AreChecked()
    {
        var badBaud = AppSettings.Default();
        badBaud.Connection.BaudRate = 0;
        var badBits = AppSettings.Default();
        badBits.Connection.DataBits = 9;

        Assert.IsFalse(SettingsValidator.Validate(badBaud).IsValid);
        Assert.IsFalse(SettingsValidator.Validate(badBits).IsValid);
    }

    /// <summary>The serial parameters are checked on their own, and an empty port name is allowed here.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="baud">A test input; see the DataRow attributes.</param>
    /// <param name="dataBits">A test input; see the DataRow attributes.</param>
    /// <param name="expectedValid">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow(9600, 8, true)]
    [DataRow(115200, 7, true)]
    [DataRow(0, 8, false)]
    [DataRow(-9600, 8, false)]
    [DataRow(9600, 4, false)]
    [DataRow(9600, 9, false)]
    public void ConnectionParameters_AreChecked(int baud, int dataBits, bool expectedValid)
    {
        var connection = new ConnectionSettings { PortName = string.Empty, BaudRate = baud, DataBits = dataBits };

        Assert.AreEqual(expectedValid, SettingsValidator.ValidateConnection(connection).IsValid);
    }

    /// <summary>A null connection is a programming error.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void NullConnection_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => SettingsValidator.ValidateConnection(null!));
    }

    /// <summary>Several problems are all reported together.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void SeveralProblems_AreAllListed()
    {
        var settings = AppSettings.Default();
        settings.AcquisitionRateSeconds = 99;
        settings.Temperature.Low = 60;
        settings.Temperature.High = 20;
        settings.Display.TemperatureWindowMinutes = 7;

        var result = SettingsValidator.Validate(settings);

        Assert.HasCount(3, result.Errors);
    }

    /// <summary>A null settings object is a programming error.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void NullSettings_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => SettingsValidator.Validate(null!));
    }
}
