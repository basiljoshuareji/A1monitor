namespace A1.Monitor.Core.Models;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The measured quantity that an alarm refers to.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public enum AlarmQuantity
{
    /// <summary>The temperature (PT1000).</summary>
    Temperature = 0,

    /// <summary>The pressure (BMP280).</summary>
    Pressure = 1,
}
