using A1.Monitor.Core.Models;

namespace A1.Monitor.Core.Device;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Builds command lines for the device and understands its replies.
/// </summary>
/// <remarks>
/// This is the only place that knows the text of the firmware CLI. Commands
/// are built only from typed values (numbers and enums), never from free
/// text, so no extra command can be injected (NFR-SEC-03). Formatting and
/// parsing are pure, which keeps them easy to unit test. Lines carry no
/// terminator; the ISerialDevice adds and removes it. There are no threshold
/// commands: thresholds are kept and checked in the backend only (decision
/// of 02-Dec-2026, because the simulator cannot set or read them).
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public interface IDeviceProtocol
{
    /// <summary>
    /// Builds "set runtimeMode" or "set simulationMode".
    /// </summary>
    /// <returns>The command line.</returns>
    /// <param name="mode">Runtime or Simulation.</param>
    /// <Exceptions>
    /// ArgumentOutOfRangeException for any other mode.
    /// </Exceptions>
    string FormatSetMode(DeviceMode mode);

    /// <summary>Builds "get mode".</summary>
    /// <returns>The command line.</returns>
    /// <Exceptions>None.</Exceptions>
    string FormatGetMode();

    /// <summary>Builds "get temperature C" (the unit is always sent).</summary>
    /// <returns>The command line.</returns>
    /// <Exceptions>None.</Exceptions>
    string FormatGetTemperature();

    /// <summary>Builds "get pressure mbar" (the unit is always sent).</summary>
    /// <returns>The command line.</returns>
    /// <Exceptions>None.</Exceptions>
    string FormatGetPressure();

    /// <summary>
    /// Builds "set temperature &lt;value&gt; C" for Simulation mode.
    /// </summary>
    /// <returns>The command line.</returns>
    /// <param name="celsius">The temperature in degrees Celsius.</param>
    /// <Exceptions>
    /// ArgumentOutOfRangeException when the value is not a real number.
    /// </Exceptions>
    string FormatSetTemperature(double celsius);

    /// <summary>
    /// Builds "set pressure &lt;value&gt; mbar" for Simulation mode.
    /// </summary>
    /// <returns>The command line.</returns>
    /// <param name="mbar">The pressure in mbar.</param>
    /// <Exceptions>
    /// ArgumentOutOfRangeException when the value is not a real number.
    /// </Exceptions>
    string FormatSetPressure(double mbar);

    /// <summary>Builds "set buzzer on|off".</summary>
    /// <returns>The command line.</returns>
    /// <param name="on">True for on, false for off.</param>
    /// <Exceptions>None.</Exceptions>
    string FormatSetBuzzer(bool on);

    /// <summary>Builds "get alarmStatus".</summary>
    /// <returns>The command line.</returns>
    /// <Exceptions>None.</Exceptions>
    string FormatGetAlarmStatus();

    /// <summary>
    /// Understands one received line.
    /// </summary>
    /// <returns>An AckMessage, ResponseMessage, NotificationMessage, or InvalidMessage; never null.</returns>
    /// <param name="line">The received line without terminator.</param>
    /// <Exceptions>
    /// None. A bad line becomes an InvalidMessage.
    /// </Exceptions>
    DeviceMessage Parse(string? line);

    /// <summary>
    /// Reads the mode from the answer to "get mode".
    /// </summary>
    /// <returns>True when the answer holds a mode word; false otherwise.</returns>
    /// <param name="response">The parsed answer.</param>
    /// <param name="mode">The mode; Unknown for modes the software does not drive.</param>
    /// <Exceptions>None.</Exceptions>
    bool TryGetMode(ResponseMessage response, out DeviceMode mode);

    /// <summary>
    /// Reads a temperature answer in Celsius.
    /// </summary>
    /// <returns>True when the answer holds a number and the unit C; false otherwise.</returns>
    /// <param name="response">The parsed answer.</param>
    /// <param name="celsius">The value in degrees Celsius.</param>
    /// <Exceptions>None.</Exceptions>
    bool TryGetTemperatureCelsius(ResponseMessage response, out double celsius);

    /// <summary>
    /// Reads a pressure answer in mbar (hPa is the same value).
    /// </summary>
    /// <returns>True when the answer holds a number and the unit mbar or hPa; false otherwise.</returns>
    /// <param name="response">The parsed answer.</param>
    /// <param name="mbar">The value in mbar.</param>
    /// <Exceptions>None.</Exceptions>
    bool TryGetPressureMbar(ResponseMessage response, out double mbar);

    /// <summary>
    /// Reads the unit word of a "value unit" answer, whatever the unit is.
    /// </summary>
    /// <returns>True when the answer holds a number followed by a unit word; false otherwise.</returns>
    /// <param name="response">The parsed answer.</param>
    /// <param name="unit">The unit word as the device sent it; empty when the answer is not valid.</param>
    /// <Exceptions>None.</Exceptions>
    /// <remarks>
    /// Used to tell a reading in the wrong unit apart from a reply that makes no sense.
    /// </remarks>
    bool TryGetReadingUnit(ResponseMessage response, out string unit);

    /// <summary>
    /// Reads the answer to "get alarmStatus".
    /// </summary>
    /// <returns>True when the three flags are present; false otherwise.</returns>
    /// <param name="response">The parsed answer.</param>
    /// <param name="status">The flags.</param>
    /// <Exceptions>None.</Exceptions>
    bool TryGetAlarmStatus(ResponseMessage response, out AlarmStatus status);
}
