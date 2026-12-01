# Design - Team A1 Temperature and Pressure Monitor (PC software)

Draft v0.1, 01-Dec-2026. Based on `specs.md`. Plan in `phases.md`. Detailed requirement IDs (FR-xxx, NFR-xxx) are in `requirements-full.md`.
To be moved onto the Tismo Design Document template when shared.
The serial protocol is a **placeholder** until the simulator arrives (see specs.md, "Serial protocol"). It is isolated behind one adapter.

## 1. Goals
Meet all *Must* items in specs.md in one week. Keep the protocol in one place (mock and simulator interchangeable). Keep logic (alarms, conversion, parsing, validation) free of I/O so MSTest can cover it. Keep the UI simple and friendly.

## 2. Architecture
Device or Simulator <-USB-UART-> **Backend (ASP.NET Core)** <-REST + SignalR-> **Frontend (Angular)**. Backend <-EF Core-> **MS SQL Server**. Backend <-> `settings.json`. Serilog logs.

Why a backend owns the port: a browser cannot reliably own a COM port for long runs, and Serilog, SQL Server and JSON files are backend concerns.

Data path (single loop, no queue or buffer): `AcquisitionService` runs one background reader loop: read line -> parse -> build `Sample` -> `AlarmEngine` -> save to SQL Server (short timeout; on failure log a warning and skip the save) -> push to SignalR hub. At 1 sample per second the insert is not a bottleneck. If a faster rate ever needs it, a channel can be added inside `AcquisitionService` only.

Decisions:
- **Device config wins:** on connect the backend reads the device config, shows it and saves it to `settings.json`. `settings.json` only pre-fills the UI while disconnected.
- **One process:** the backend also serves the built Angular files for the demo. `ng serve` is used only during development.
- **Alarms in the backend only:** the UI colours points from the in-range flags sent with each sample and does not re-check limits.
- **Database outage:** live view and alarms continue; samples during the outage are not saved (accepted).

## 3. Repository layout (monorepo)
```
docs/        specs.md, phases.md, design.md, requirements-full.md, later: interface, release note
backend/     A1.Monitor.sln; src/A1.Monitor.Core, .Infrastructure, .Api; tests/A1.Monitor.Tests (MSTest)
frontend/    Angular app
simulator/   simulator notes and scripts (when it arrives)
```
Dependencies: Api -> Infrastructure -> Core. Core depends on nothing.

## 4. Backend

**Core (models and pure logic)**
- Models: `Sample` (time, temp, pressure, mA, mode, in-range flags, the four limits active when it was taken), `AlarmEvent`, `CalibrationRecord`, `AppSettings` (with `Default()`), `ThresholdRange` (`IsInRange`), `DeviceMode` (Runtime, Simulation, Calibration).
- `ISerialDevice`: connect, disconnect, send, events for received messages.
- `IDeviceProtocol`: format commands, parse lines into typed messages.
- `CurrentLoopConverter`: pressure -> 4-20 mA, linear: mA = 4 + (p - low) / (high - low) * 16. Default range 300-1100 hPa (the BMP280 range), so 300 = 4 mA, 650 = 11.0 mA, 1100 = 20 mA. The range is a setting, not hard-coded, because it is provisional until the firmware range is known (the PDF's 400-900 hPa is only an example). The backend computes the mA value itself and clamps defensively.
- `AlarmEngine`: sample + thresholds -> alarm start/end events; keeps the active-alarm state. No hysteresis in v1.
- `SettingsValidator`: numeric, in sensor range, low < high, acquisition rate 1 to 5 s.

**Infrastructure**
- `SerialPortDevice` wraps `System.IO.Ports.SerialPort`; reads lines, handles port loss.
- `MockDevice`: in-memory device; smooth temp/pressure signal with optional noise, answers commands, supports all three modes, keeps thresholds like an EEPROM. Used for development, demos, tests.
- `PlaceholderProtocol` now; `SimulatorProtocol` added in Phase 5.
- `JsonSettingsStore`: `%APPDATA%\A1Monitor\settings.json`; atomic write (temp file then replace); missing or corrupt file -> defaults + warning.
- `MonitorDbContext` (EF Core, migrations), repositories for samples, alarms, calibrations; range query with down-sampling and a threshold mode (stored or current limits).

**Api**
- `AcquisitionService` (hosted service; runs the reader loop and wraps the database save in try/catch), `DeviceSessionService` (connection, mode, config write/read-back, calibration state machine), `MonitorHub` (SignalR).
- Controllers: Connection, Mode, Settings, Simulation, Calibration, Archive, Alarms.
- `Program.cs`: DI, Serilog, CORS for the Angular origin, localhost only, global exception middleware.

**Swapping the device:** `DeviceSessionService` depends only on `ISerialDevice` + `IDeviceProtocol`. A config value picks Mock or SerialPort and the protocol. Phase 5 = one new protocol class + one registration.

## 5. Data
| Table | Columns | Notes |
|---|---|---|
| Samples | Id (bigint), TimestampUtc (datetime2, indexed), Temperature, Pressure, CurrentMa, Mode, TemperatureInRange, PressureInRange, TempLow, TempHigh, PresLow, PresHigh | Largest table. Index on time. The four limits are the ones active when the sample was stored (needed for the archive "stored thresholds" mode and its threshold lines). |
| Alarms | Id, StartUtc, EndUtc (null while active), Quantity, Type (Low/High), Value, Limit, Acknowledged | One row per event. |
| Calibrations | Id, TimestampUtc, Point, ReferenceTemperature, RawValue, Offset, Gain | Final fields after real protocol (D4). |

- Connection string from user secrets or environment, never in source control.
- Settings JSON shape (field names proposed): `connection{portName, baudRate, dataBits, parity, stopBits}`, `mode`, `acquisitionRateSeconds`, `temperature{low, high}`, `pressure{low, high}` (defaults 300 and 1100 hPa), `currentLoop{lowHpa, highHpa}` (defaults 300 and 1100), `display{graphWindowMinutes}` (60, 360 or 720; default 60). There is no sound setting: the alarm is a buzzer icon only.
- Sample example: device line `DATA,24.8,650.0,11.0` becomes `{"timestampUtc":"2026-12-02T09:15:03.412Z","temperature":24.8,"pressure":650.0,"currentMa":11.0,"mode":"Runtime","temperatureInRange":true,"pressureInRange":true,"tempLow":15.0,"tempHigh":50.0,"presLow":300.0,"presHigh":1100.0}`. With temperature 12.4 and a low limit of 15.0, `temperatureInRange` is false, the point is red, and `AlarmEngine` creates an alarm event (quantity Temperature, type Low, value 12.4, limit 15.0).
- Archive down-sampling: above about 5000 points, return buckets (min, max, avg) so spikes stay visible and the graph stays fast. Zooming in re-queries the zoomed range with the same point budget, so finer detail appears.
- Archive colouring is decided in the backend, so the UI still never re-checks limits. Mode `stored`: a point or bucket is red if any stored in-range flag in it is false, and threshold lines come from the stored limits. Mode `current`: red if min < low or max > high against the current limits. The user picks the mode.

## 6. Key flows
- **Connect:** UI -> `POST /api/connection/connect` -> open port -> send `GET CFG` -> device config wins: show it and save it to settings.json -> push `connectionState` and `configChanged` -> samples then stream as `sample` (and `alarm` on change).
- **Thresholds:** UI validates -> `PUT /api/settings/thresholds` -> backend validates again -> SET commands -> `GET CFG` -> save the device values to settings.json -> push `configChanged`. UI shows the read-back values.
- **Alarms:** each sample checked per quantity; in-range -> out-of-range creates `AlarmEvent` (start), the reverse ends it; saved, then pushed as `alarm`.
- **Simulation input:** mode = Simulation -> `POST /api/simulation/input` -> range check -> `SIM <t> <p>` -> next `DATA` flows like a normal sample.
- **Calibration:** `Idle -> Started -> Point1Captured -> Point2Captured -> Stopped`; backend enforces the order, sends the CLI command per step, stores a `CalibrationRecord` on capture, reads back EEPROM values at the end.
- **Start:** load settings (or defaults), Serilog, migrations, hosted services, serve Angular files (UI in about 3 s). **Shutdown:** stop acquisition, close port, flush logs.

## 7. Interfaces (details go into the Interface Document)
**REST (proposed):** `GET /api/connection/ports`; `POST /api/connection/connect|disconnect`; `GET /api/connection/state`; `PUT /api/mode`; `GET|PUT /api/settings`; `POST /api/settings/reset`; `PUT /api/settings/thresholds`; `PUT /api/settings/rate`; `POST /api/device/read-config|write-config`; `POST /api/simulation/input`; `POST /api/calibration/start|point|stop`; `GET /api/calibration/history`; `GET /api/archive/samples?from=&to=&maxPoints=&thresholds=stored|current`; `GET /api/alarms?from=&to=`; `POST /api/alarms/{id}/ack`.
**SignalR events (server to client):** `sample`, `alarm`, `connectionState`, `modeChanged`, `configChanged`, `error`.
**Errors:** problem-details JSON with a short friendly message, no stack traces.

## 8. Frontend
- Layout: top bar = connection (port, baud, ...) + Connect + status + mode switch + calibration start. Centre-left = live temperature and pressure graphs. Right column = current values (incl. 4-20 mA), thresholds (Apply, Reset), alarms (active + list). Tabs: Live, Archive, Calibration, Simulation, Settings.
- Angular standalone components. Services: Connection, LiveData (SignalR), Settings, Archive, Alarm. Components: ConnectionPanel, ModeSwitch, LiveGraphs (window dropdown, zoom), CurrentValues, ThresholdPanel, AlarmPanel (buzzer icon), ArchiveView (threshold mode selector), CalibrationWizard, SimulationPanel, SettingsView.
- Live data in a bounded circular buffer sized for the longest window, 12 h (43,200 points per series at 1 s; flat memory). On page load or reconnect the buffer is refilled from the archive endpoint. Points are coloured green or red from the in-range flags on each sample; the UI does not re-check limits.
- Live window: dropdown 1 h (default), 6 h, 12 h. Zoom in and out on the live graph (on the buffer) and on the archive graph (re-queries the zoomed range).
- Alarm indicator: a buzzer icon in the AlarmPanel while any value is out of range, with no sound. It is red because it means out of range.
- Graph library chosen in Phase 4; must support per-point or per-segment colour, threshold lines and zoom (Chart.js with a zoom plugin, or ECharts).
- Colour tokens as CSS variables; green and red only for in-range and out-of-range meaning.
- Every control has a friendly tooltip; disabled controls say why. UI validates (numeric, range, low < high) with plain-word messages; backend validates again.

## 9. Cross-cutting
- **Logging:** Serilog, rolling daily file (a console sink only in development), source context; serial traffic at Debug, connect/alarms/errors at Information/Warning/Error; no secrets.
- **Config:** `appsettings.json` (host), `settings.json` (user settings), secrets (database).
- **Security:** localhost only; commands built only through `IDeviceProtocol` (no raw UI text goes to the port).
- **Code comments:** PDF Appendix 1 class and function headers on every C# file; same style in TypeScript.

## 10. Testing (MSTest)
Core logic (converter, alarm engine, validator); protocol (parse good and bad lines, format every command); settings (save, load, missing, corrupt, reset); services with `MockDevice` (connect, mode change, threshold apply and read-back, calibration order); repositories (in-memory or LocalDB). Frontend tests only if time allows. Final acceptance uses the checklist in `requirements-full.md` section 11.

## 11. Open design points
| # | Point | Decide by |
|---|---|---|
| D1 | .NET and Angular versions | Phase 2 |
| D2 | Graph library (Chart.js with a zoom plugin, or ECharts): needs per-point colour, threshold lines and zoom | Phase 4 |
| D4 | Calibration data fields after the real protocol is known | Phase 5 |
| D6 | Pressure range and 4-20 mA mapping: confirm with the firmware or simulator | Phase 5 |
| D7 | Reply routing: commands and their replies (ACK, CFG, ERR) arrive on the same stream as DATA lines. Proposal: the reader loop sorts lines (DATA to the sample path, replies to the waiting request, with a timeout) | Section 4 review |
