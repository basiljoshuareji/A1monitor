namespace A1.Monitor.Core.Device;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The temperature and pressure the user sent in Simulation mode (FR-SIM-01).
/// </summary>
/// <remarks>
/// The backend holds these values until the user switches back to Runtime
/// mode (or the connection ends). The live view and the alarms use them,
/// because the real simulator does not always keep the values it was sent (a
/// running pressure wave overrides a manual pressure).
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed record SimulationValues(double Temperature, double Pressure);
