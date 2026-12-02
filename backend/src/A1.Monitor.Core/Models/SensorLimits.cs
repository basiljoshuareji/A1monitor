namespace A1.Monitor.Core.Models;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The measuring ranges of the two sensors, used to validate user input.
/// </summary>
/// <remarks>
/// The pressure range is the BMP280 range and is provisional until the
/// firmware range is confirmed (specs.md, open question 7). The temperature
/// range is a provisional PT1000 working range chosen by the software team
/// because the requirements do not state one. Both are constants in one
/// place so they are easy to change.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public static class SensorLimits
{
    /// <summary>Lowest accepted temperature in degrees Celsius (provisional).</summary>
    public const double TemperatureMinC = -50.0;

    /// <summary>Highest accepted temperature in degrees Celsius (provisional).</summary>
    public const double TemperatureMaxC = 150.0;

    /// <summary>Lowest accepted pressure in mbar (BMP280 range, provisional).</summary>
    public const double PressureMinHpa = 300.0;

    /// <summary>Highest accepted pressure in mbar (BMP280 range, provisional).</summary>
    public const double PressureMaxHpa = 1100.0;

    /// <summary>Shortest allowed acquisition (polling) interval in seconds.</summary>
    public const int RateMinSeconds = 1;

    /// <summary>Longest allowed acquisition (polling) interval in seconds.</summary>
    public const int RateMaxSeconds = 5;
}
