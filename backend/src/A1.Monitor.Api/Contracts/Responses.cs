using A1.Monitor.Core.Device;
using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;

namespace A1.Monitor.Api.Contracts;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Answer of GET /api/settings: the settings and, when the file was missing or
/// corrupt at start, a warning for the user (FR-CFG-06).
/// </summary>
//////////////////////////////////////////////////////////////////////////
public sealed record SettingsResponse(AppSettings Settings, string? Warning);

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Answer of GET /api/live/state: everything a page needs right after it loads.
/// </summary>
/// <remarks>
/// LatestSample is null until the first reading and after a disconnect, so the
/// screen never shows a stale value. DatabaseAvailable is false while the
/// database is down (FR-DAT-05).
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed record LiveStateResponse(
    ConnectionStatus Connection,
    Sample? LatestSample,
    IReadOnlyList<AlarmEvent> ActiveAlarms,
    bool DatabaseAvailable);

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Answer of GET /api/health.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public sealed record HealthResponse(string Status, string Database, string SettingsFile, string Device);
