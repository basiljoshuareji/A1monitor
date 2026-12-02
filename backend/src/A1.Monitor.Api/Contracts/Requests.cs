using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;

namespace A1.Monitor.Api.Contracts;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Body of POST /api/connection/connect. Every field is optional; a missing field
/// uses the value saved in settings.json.
/// </summary>
/// <remarks>
/// This file holds all the JSON bodies that the UI sends to the API. Every value
/// is checked again in the backend (NFR-REL-03), so these types only describe the
/// shape. Enums travel as text, for example "Runtime" or "Even".
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed record ConnectRequest(string? PortName, int? BaudRate, int? DataBits, Parity? Parity, StopBits? StopBits);

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Body of PUT /api/mode.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public sealed record ModeRequest(DeviceMode Mode);

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Body of PUT /api/settings/thresholds: the user's limits, kept in the backend only.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public sealed record ThresholdsRequest(ThresholdSettings Temperature, ThresholdSettings Pressure);

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Body of PUT /api/settings/rate: the acquisition (polling) interval in seconds, 1 to 5.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public sealed record RateRequest(int Seconds);

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Body of PUT /api/settings/display: the live graph window in minutes (60, 360 or 720).
/// </summary>
//////////////////////////////////////////////////////////////////////////
public sealed record DisplayRequest(int GraphWindowMinutes);

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Body of POST /api/simulation/input: manual values for Simulation mode.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public sealed record SimulationInputRequest(double Temperature, double Pressure);
