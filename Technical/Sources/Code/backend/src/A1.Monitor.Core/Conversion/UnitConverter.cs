namespace A1.Monitor.Core.Conversion;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Converts between the units the device CLI can use and the units the
/// software works in (degrees Celsius and mbar).
/// </summary>
/// <remarks>
/// Pure functions. mbar and hPa are the same value, so no conversion is
/// needed between them.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public static class UnitConverter
{
    /// <summary>One psi expressed in mbar.</summary>
    public const double MbarPerPsi = 68.94757293168361;

    /// <summary>
    /// Converts degrees Fahrenheit to degrees Celsius.
    /// </summary>
    /// <returns>The temperature in degrees Celsius.</returns>
    /// <param name="fahrenheit">The temperature in degrees Fahrenheit.</param>
    /// <Exceptions>None.</Exceptions>
    public static double FahrenheitToCelsius(double fahrenheit) => (fahrenheit - 32.0) * 5.0 / 9.0;

    /// <summary>
    /// Converts degrees Celsius to degrees Fahrenheit.
    /// </summary>
    /// <returns>The temperature in degrees Fahrenheit.</returns>
    /// <param name="celsius">The temperature in degrees Celsius.</param>
    /// <Exceptions>None.</Exceptions>
    public static double CelsiusToFahrenheit(double celsius) => (celsius * 9.0 / 5.0) + 32.0;

    /// <summary>
    /// Converts psi to mbar.
    /// </summary>
    /// <returns>The pressure in mbar.</returns>
    /// <param name="psi">The pressure in psi.</param>
    /// <Exceptions>None.</Exceptions>
    public static double PsiToMbar(double psi) => psi * MbarPerPsi;

    /// <summary>
    /// Converts mbar to psi.
    /// </summary>
    /// <returns>The pressure in psi.</returns>
    /// <param name="mbar">The pressure in mbar.</param>
    /// <Exceptions>None.</Exceptions>
    public static double MbarToPsi(double mbar) => mbar / MbarPerPsi;
}
