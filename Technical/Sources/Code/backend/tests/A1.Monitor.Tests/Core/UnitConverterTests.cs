using A1.Monitor.Core.Conversion;

namespace A1.Monitor.Tests.Core;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the temperature and pressure unit conversions.
/// </summary>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class UnitConverterTests
{
    /// <summary>Known Fahrenheit and Celsius pairs convert both ways.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="fahrenheit">A test input; see the DataRow attributes.</param>
    /// <param name="celsius">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow(32.0, 0.0)]
    [DataRow(212.0, 100.0)]
    [DataRow(-40.0, -40.0)]
    [DataRow(77.0, 25.0)]
    public void Temperature_ConvertsBothWays(double fahrenheit, double celsius)
    {
        Assert.AreEqual(celsius, UnitConverter.FahrenheitToCelsius(fahrenheit), 1e-9);
        Assert.AreEqual(fahrenheit, UnitConverter.CelsiusToFahrenheit(celsius), 1e-9);
    }

    /// <summary>One psi is about 68.9476 mbar, and the conversion round-trips.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Pressure_ConvertsBothWays()
    {
        Assert.AreEqual(68.9476, UnitConverter.PsiToMbar(1.0), 0.0001);
        Assert.AreEqual(1.0, UnitConverter.MbarToPsi(UnitConverter.PsiToMbar(1.0)), 1e-12);
        Assert.AreEqual(14.5038, UnitConverter.MbarToPsi(1000.0), 0.0001);
    }
}
