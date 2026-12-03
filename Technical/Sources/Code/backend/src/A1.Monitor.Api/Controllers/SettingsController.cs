using A1.Monitor.Api.Contracts;
using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;
using A1.Monitor.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;

namespace A1.Monitor.Api.Controllers;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Reads and changes the user settings: thresholds, rate, graph window and reset
/// (FR-THR-01 to FR-THR-05, FR-ACQ-03, FR-CFG-01 to FR-CFG-06).
/// </summary>
/// <remarks>
/// Routes: GET /api/settings, PUT /api/settings/thresholds, PUT /api/settings/rate,
/// PUT /api/settings/display, POST /api/settings/reset. Thresholds are backend-only
/// and are never sent to the device. Every change is checked again here and saved
/// to settings.json; the UI is told through the configChanged event.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
[ApiController]
[Route("api/settings")]
public sealed class SettingsController : ControllerBase
{
    private readonly SettingsService _settings;

    /// <summary>
    /// Creates the controller.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="settings">The settings service.</param>
    /// <Exceptions>None.</Exceptions>
    public SettingsController(SettingsService settings)
    {
        _settings = settings;
    }

    /// <summary>
    /// Gives the current settings, the limits they are checked against and the start-up warning, if any.
    /// </summary>
    /// <returns>The settings, the limits and a warning (null when the settings file was fine).</returns>
    /// <Exceptions>None.</Exceptions>
    [HttpGet]
    public ActionResult<SettingsResponse> Get()
    {
        var limits = new SettingsLimits(
            SensorLimits.TemperatureMinC,
            SensorLimits.TemperatureMaxC,
            SensorLimits.PressureMinHpa,
            SensorLimits.PressureMaxHpa,
            SensorLimits.RateMinSeconds,
            SensorLimits.RateMaxSeconds,
            SettingsValidator.AllowedWindowMinutes);
        return Ok(new SettingsResponse(_settings.Current, _settings.LoadWarning, limits));
    }

    /// <summary>
    /// Sets the low and high limit of temperature and pressure.
    /// </summary>
    /// <returns>The new settings.</returns>
    /// <param name="request">The limits.</param>
    /// <Exceptions>
    /// 400 with plain-word messages when a limit is not valid.
    /// </Exceptions>
    [HttpPut("thresholds")]
    public ActionResult<AppSettings> PutThresholds([FromBody] ThresholdsRequest request)
    {
        return Ok(_settings.UpdateThresholds(request.Temperature, request.Pressure));
    }

    /// <summary>
    /// Sets the acquisition rate; it takes effect on the next cycle.
    /// </summary>
    /// <returns>The new settings.</returns>
    /// <param name="request">The interval in seconds, 1 to 5.</param>
    /// <Exceptions>
    /// 400 when the rate is not allowed.
    /// </Exceptions>
    [HttpPut("rate")]
    public ActionResult<AppSettings> PutRate([FromBody] RateRequest request) => Ok(_settings.UpdateRate(request.Seconds));

    /// <summary>
    /// Sets the window of the live temperature graph, the live pressure graph or both.
    /// </summary>
    /// <returns>The new settings.</returns>
    /// <param name="request">The windows in minutes (30, 60 or 180); a graph that is left out keeps its window.</param>
    /// <Exceptions>
    /// 400 when no window is given or a window is not one of the options.
    /// </Exceptions>
    [HttpPut("display")]
    public ActionResult<AppSettings> PutDisplay([FromBody] DisplayRequest request) => Ok(_settings.UpdateGraphWindow(request.TemperatureWindowMinutes, request.PressureWindowMinutes));

    /// <summary>
    /// Restores the built-in defaults. The UI asks the user to confirm first.
    /// </summary>
    /// <returns>The default settings.</returns>
    /// <Exceptions>None.</Exceptions>
    [HttpPost("reset")]
    public ActionResult<AppSettings> Reset() => Ok(_settings.Reset());
}
