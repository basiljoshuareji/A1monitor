# Design - Team A1 Temperature and Pressure Monitor (PC software)

Draft v0.1, 01-Dec-2026. Based on `specs.md`. Plan in `phases.md`. Detailed requirement IDs (FR-xxx, NFR-xxx) are in `requirements-full.md`.
The Tismo-template version is `software-design-document.docx` (draft 0.1, built from this file). Keep both in step: this file is the working copy.
The serial protocol is the **real CLI** (see specs.md, "Serial protocol" and "Observed on the real simulator"; checked on 02-Dec-2026). It is isolated behind one adapter. The device is **polled** (`get temperature`, `get pressure`); it pushes nothing. **Thresholds are backend-only**: the simulator cannot set or read them, so the backend keeps them in `settings.json` and checks every sample against them.

## 1. Goals
Meet all *Must* items in specs.md in one week. Keep the protocol in one place (mock and simulator interchangeable). Keep logic (alarms, conversion, parsing, validation) free of I/O so MSTest can cover it. Keep the UI simple and friendly.

## 2. Architecture
Device or Simulator <-USB-UART-> **Backend (ASP.NET Core)** <-REST + SignalR-> **Frontend (Angular)**. Backend <-EF Core-> **MS SQL Server**. Backend <-> `settings.json`. Serilog logs.

Why a backend owns the port: a browser cannot reliably own a COM port for long runs, and Serilog, SQL Server and JSON files are backend concerns.

Data path (single loop, no queue or buffer): `AcquisitionService` runs one background loop that **polls** the device once per acquisition interval (1 to 5 s): send `get temperature`, wait for the `RSP` reply, send `get pressure`, wait for its reply -> parse -> build `Sample` (timestamp = time of the second reply) -> `AlarmEngine` against the settings thresholds -> save to SQL Server (short timeout; on failure log a warning and skip the save) -> push to SignalR hub. Each reply takes about 0.1 s, so one poll takes about 0.2 s, well inside a 1 s interval. Only one exchange is on the wire at a time (a `SemaphoreSlim` in `DeviceSessionService`), so a reply belongs to the command sent just before it. Stale or unexpected lines are logged and dropped, and every wait has a timeout (about 1 s). If a faster rate ever needs it, a channel can be added inside `AcquisitionService` only.

Decisions:
- **Mode: Runtime after every connect. Everything else: the backend.** On connect the backend reads the mode (`get mode`) and, if the device is still in Simulation, switches it to Runtime (`set runtimeMode`). Thresholds, the acquisition rate and the display settings live in `settings.json` and are applied by the backend; they are never sent to the device. `settings.json` pre-fills the UI while disconnected.
- **Thresholds are backend-only (decision 02-Dec-2026):** low and high per quantity. A sample below the low limit or above the high limit starts an alarm. The software's own alarm is the single source of truth (decision 02-Dec-2026): the device's alarm flags (`get alarmStatus`) are neither polled nor shown. The simulator's own window (20 to 30 C and 400 to 900 hPa) only describes the range of values it produces.
- **One process:** the backend also serves the built Angular files for the demo. `ng serve` is used only during development.
- **Alarms in the backend only:** the UI colours points from the in-range flags sent with each sample and does not re-check limits.
- **Database outage:** live view and alarms continue; samples during the outage are not saved (accepted).

## 3. Repository layout (monorepo)
The repository root follows the company folder structure (`Client Provided`, `Project Management`, `Quality Assurance`, `Technical`). The code lives in `Technical/Sources/Code`:
```
docs/        specs.md, phases.md, design.md, requirements-full.md, later: interface, release note
backend/     A1.Monitor.sln; src/A1.Monitor.Core, .Infrastructure, .Api; tests/A1.Monitor.Tests (MSTest)
frontend/    Angular app
simulator/   simulator notes and scripts (when it arrives)
```
Dependencies: Api -> Infrastructure -> Core. Core depends on nothing.

## 4. Backend

**Core (models and pure logic)**
- Models: `Sample` (time, temp, pressure, mA, mode, in-range flags, the four limits active when it was taken), `AlarmEvent`, `AppSettings` (with `Default()`), `ThresholdRange` (`IsInRange`), `DeviceMode` (Runtime, Simulation; a third value `Unknown` covers anything else the device reports, because calibration is out of scope).
- `ISerialDevice`: connect, disconnect, send one line, events `LineReceived` and `ConnectionLost`. Lines move without their terminator.
- `IDeviceProtocol`: format commands (always with an explicit unit; no threshold or calibration commands) and parse lines into `AckMessage`, `ResponseMessage`, `NotificationMessage` or `InvalidMessage`; typed readers for mode, temperature, pressure and alarm status.
- `AlarmEngine`: sample + thresholds -> alarm start/end events per quantity; keeps the active-alarm state. A value below the low limit gives type Low, above the high limit type High; moving straight from one to the other ends one event and starts the next. No hysteresis in v1.
- `SettingsValidator`: numeric, in sensor range, low < high, acquisition rate 1 to 5 s.

**Infrastructure**
- `SerialPortDevice` (Phase 3) wraps `System.IO.Ports.SerialPort`; sends the line plus CR, splits received text on CR and LF and skips empty lines (the simulator ends replies with CR CR LF), handles port loss.
- `MockDevice` (built): in-memory device that answers the CLI exactly as the checked simulator does (mode words `RUNTIME` and `SIMULATION`, `hPa`, `RSP ERROR`, threshold commands refused, fixed alarm window, no NOTIFY). Runtime mode gives smooth waves; Simulation mode holds the values the software sets. Used for development, demos, tests.
- `CliProtocol` (built): the one protocol class, used by both the mock and the real port.
- `JsonSettingsStore`: `%APPDATA%\A1Monitor\settings.json`; atomic write (temp file then replace); missing or corrupt file -> defaults + warning.
- `MonitorDbContext` (EF Core, migrations), repositories for samples and alarms; range query with down-sampling and a threshold mode (stored or current limits).

**Api**
- The services live in `Infrastructure/Services` so that MSTest can cover them without a web server: `DeviceSessionService` (connection, mode write and read-back, simulation input, reading values; one exchange at a time with a timeout), `AcquisitionService` (hosted service; the one polling loop; every database call in try/catch with a 2 s timeout and a 10 s retry interval), `SettingsService` (settings in memory plus settings.json; validates again before saving), `ArchiveService` (range query, point budget, colouring), `AlarmService` (history and acknowledge), `LiveState` (newest sample and active alarms for a page that loads). The pure rules are in Core: `AlarmEngine`, `SampleBuilder`, `SampleDownsampler`, `LineAssembler`.
- In the Api project: controllers (Connection, Mode, Settings, Simulation, Archive, Alarms, Live, Health), `MonitorHub` and `SignalRLiveNotifier` (SignalR, behind `ILiveNotifier`), `GlobalExceptionHandler`.
- `Program.cs`: DI, Serilog (one logger per host), the device chosen by `Device:Type` (Mock or SerialPort), CORS for the Angular origin only, localhost only (host filtering and the Kestrel address), global exception handler, OpenAPI document and the development test page in Development only. `IDbContextFactory` is used instead of a scoped context because the services are singletons.

**Swapping the device:** `DeviceSessionService` depends only on `ISerialDevice` + `IDeviceProtocol`. A config value (`Device:Type`) picks Mock or SerialPort; the default is SerialPort (since Phase 5), and Mock must be asked for. The protocol class is already the real one, so Phase 5 only verifies the real port against the simulator.

## 5. Data
| Table | Columns | Notes |
|---|---|---|
| Samples | Id (bigint), TimestampUtc (datetime2, indexed), Temperature, Pressure, Mode, TemperatureInRange, PressureInRange, TempLow, TempHigh, PresLow, PresHigh | Largest table. Index on time. The four limits are the ones active when the sample was stored (needed for the archive "stored thresholds" mode and its threshold lines). |
| Alarms | Id, StartUtc, EndUtc (null while active), Quantity, Type (Low/High), Value, Limit, Acknowledged | One row per event. |

- Connection string from user secrets or environment, never in source control.
- Settings JSON shape (field names proposed): `connection{portName, baudRate, dataBits, parity, stopBits}`, `mode`, `acquisitionRateSeconds`, `temperature{low, high}`, `pressure{low, high}` (defaults 300 and 1100 hPa), `display{temperatureWindowMinutes, pressureWindowMinutes}` (each 30, 60 or 180; default 60; the PUT of `/api/settings/display` changes one or both). There is no sound setting: the alarm is a buzzer icon only.
- Sample example: the replies `RSP 24.80 C` (to `get temperature C`) and `RSP 650.00 hPa` (to `get pressure mbar`) become `{"timestampUtc":"2026-12-02T09:15:03.412Z","temperature":24.8,"pressure":650.0,"mode":"Runtime","temperatureInRange":true,"pressureInRange":true,"tempLow":15.0,"tempHigh":50.0,"presLow":300.0,"presHigh":1100.0}`. With temperature 12.4 and a low limit of 15.0, `temperatureInRange` is false, the point is red, and `AlarmEngine` creates an alarm event (quantity Temperature, type Low, value 12.4, limit 15.0).
- Archive down-sampling: above about 5000 points, return buckets (min, max, avg) so spikes stay visible and the graph stays fast. Zooming in re-queries the zoomed range with the same point budget, so finer detail appears.
- Archive colouring is decided in the backend, so the UI still never re-checks limits. Mode `stored`: a point or bucket is red if any stored in-range flag in it is false, and threshold lines come from the stored limits. Mode `current`: red if min < low or max > high against the current limits. The user picks the mode.

## 6. Key flows
- **Connect:** UI -> `POST /api/connection/connect` -> open port -> `get mode` -> if the device is in Simulation, `set runtimeMode` -> show Runtime -> push `connectionState` and `modeChanged` -> the polling loop starts and samples stream as `sample` (and `alarm` on change).
- **Thresholds:** UI validates -> `PUT /api/settings/thresholds` -> backend validates again -> save to settings.json -> push `configChanged`. Nothing is sent to the device. The next sample is checked against the new limits.
- **Alarms:** each polled sample is checked per quantity against the settings thresholds; in range -> out of range creates `AlarmEvent` (start), the reverse ends it; saved, then pushed as `alarm`.
- **Mode:** UI -> `PUT /api/mode` -> `set runtimeMode` or `set simulationMode` -> `ACK 0` -> `get mode` read-back -> push `modeChanged`. Any ACK other than 0 is shown to the user in plain words.
- **Simulation input:** mode = Simulation -> `POST /api/simulation/input` -> range check -> `set temperature <v> C` and `set pressure <v> mbar` (each must get `ACK 0`) -> `DeviceSessionService` holds the two values (`HeldSimulation`) until the mode leaves Simulation (switch to Runtime, disconnect, lost connection or a new connect). The acquisition loop still polls every cycle: the saved `Samples` row keeps the polled values, while the live sample (live state and `sample` push) and the alarm engine use the held values. In Runtime mode the device answers `ACK 3`.
- **Start:** load settings (or defaults), Serilog, migrations, hosted services, serve Angular files (UI in about 3 s). **Shutdown:** stop acquisition, close port, flush logs.

## 7. Interfaces (details go into the Interface Document)
**REST (built in Phase 3):** `GET /api/health`; `GET /api/connection/ports`; `GET /api/connection/state`; `POST /api/connection/connect` (optional body, missing fields use the saved values); `POST /api/connection/disconnect`; `PUT /api/mode`; `GET /api/settings`; `PUT /api/settings/thresholds`; `PUT /api/settings/rate`; `PUT /api/settings/display`; `POST /api/settings/reset`; `POST /api/simulation/input`; `GET /api/live/state`; `GET /api/archive/samples?from=&to=&maxPoints=&thresholds=stored|current`; `GET /api/alarms/active`; `GET /api/alarms?from=&to=`; `POST /api/alarms/{id}/ack`. (A general `PUT /api/settings` was dropped: each setting has its own validated endpoint.)
**SignalR (server to client), hub at `/hubs/monitor`, enums as text:** `sample` (the Sample), `alarm` (`{kind: Started|Ended, alarm}`), `connectionState` (`{state, mode, portName, message}`), `modeChanged` (`{mode}`), `configChanged` (the settings), `error` (`{level: Info|Warning|Error, message}`).
**Errors:** problem-details JSON with a short friendly message, no stack traces. 400 invalid input (with an `errors` list), 404 unknown alarm, 409 device state (not connected, already connected, refused by the device, port cannot be opened), 502 reply not understood, 503 database not available, 504 device did not answer, 500 anything else (details only in the log).

## 8. Frontend
- Layout (built in Phase 4): top bar = the title "Pressure and Temperature Monitor", a "Port Settings" button, Connect or Disconnect and, together at the right end, the mode switch and the status chip (mode switch first). The port, Refresh, baud rate, data bits, parity and stop bits are in the Port Settings panel, which is closed on load; the choices are kept while it is closed and used by Connect. The Port Settings button is disabled while connected (tooltip "Go to settings to see the port settings") and an open panel closes at connect. Below the top bar: notices; an alarm shows as a pop-up box at the top right over the page (with an OK button), so the page never moves. The **Settings** tab shows the window of each live graph, the current port settings as read-only text and Reset to defaults. Tabs: **Live** (graphs in the centre, each card with its own "Show the last" dropdown before its + button; in the right column the Simulation input card, only while the device is in Simulation mode, then current values, limits with the rate, and alarms), **Archive**, **Settings**; there is no Simulation tab. The **Archive** tab is added in Phase 6. The page fills the browser window: the Live tab takes all the height below the tabs (the side column scrolls if the window is short), and the two graph cards share that height equally and resize with the window.
- Angular 22, standalone components, zoneless, state in signals, no router (the tabs Live, Archive and Settings inside the shell), in `frontend/src/app`. Services: `ApiService` (the only place that knows the REST routes; every failure becomes an `ApiError` with a friendly message) and `LiveDataService` (SignalR connection, the graph buffer, settings, connection, alarms and notices; loads everything on start, retries until the backend is reachable, reloads after a reconnect). Pure, unit-tested logic in `core/`: `SampleBuffer`, `decimate`, `split-series`, `zoom`, `validation`, `alarm-text`. Components in `features/`: ConnectionPanel (with the mode switch), LiveGraphs (the container of the two cards) with two cards, each with its own window choice, +, - and Back to live, TemperatureTimeGraph ("Temperature vs Time") and PressureTimeGraph ("Pressure vs Time"), which extend one abstract base class `TimeGraphBase` and share one template, plus MonitorChart (the ECharts drawing part), CurrentValues, ThresholdPanel (limits and rate), AlarmPanel, SimulationPanel, SettingsView; in `shared/`: BuzzerIcon.
- Live data in a bounded circular buffer sized for the longest window, 12 h (43,200 points per series at 1 s; flat memory). On page load or reconnect the buffer is refilled from the archive endpoint (20000 points, stored colours). Each graph draws at most 1500 points: the range is cut into buckets that keep the lowest, the highest and the first out-of-range reading, and a gap in the data is a break in the line. Colours come from the in-range flags that the backend decided on each sample; the UI never re-checks limits. ECharts cannot colour a line by a flag, so the line is drawn as a green and a red series, and a segment takes the colour of its end point.
- Zoom (per graph: each card has its own zoom in, zoom out and "Back to live" buttons in its header): mouse wheel, drag (pan), or the buttons; zooming draws the range again from the buffer with the same budget (finer detail); "Back to live" returns to the whole live window. The wheel is handled by our own listener, not by ECharts, because ECharts cannot zoom out past the range it shows: scroll up zooms in and scroll down zooms out with the same exponential step (`exp(delta * 0.002)`, about 1.22 per mouse notch, so one turn up and one turn down undo each other), and the page does not scroll over a graph. Zoom depends on the cursor (changed 03-Dec-2026) and works anywhere in the graph box, also over the axes and margins. The buttons, and the wheel with the cursor at the right edge (the last tenth of the plot and the margin right of it, `inRightEdgeZone`), stay live: only the visible span changes (`liveSpan`), the right edge stays at "now" and slides with the clock. The wheel with the cursor anywhere else zooms around the time under the cursor (`timeAtPixel`, `zoomAround`) and freezes the view on that part of the history; a view that reaches the present is live again, and zooming out stops at the live window. A drag into the past also freezes the view on a fixed range (the buttons then zoom around its centre); dragging back to the right edge makes it live again. Zooming out stops at the live window (the view goes back to live); zooming in stops at 5 seconds. Each graph has its own zoom state (changed 03-Dec-2026): the + and - buttons, "Back to live", the wheel and a drag on a graph change only that graph; choosing another window in the shared dropdown puts both graphs back to live.
- Archive tab (03-Dec-2026): laid out like the Live tab (flex row): the two graph cards in the first column, the "Archive" card (From and To in local time, Show, quick ranges, the choice of limits) in the second column and, only while "the current limits" is chosen, the Limits card of the Live tab without the reading rate (`ThresholdPanelComponent` with `showRate` false; both cards show and change the same saved limits, so Apply recolours the archive). `ArchiveComponent` provides `ArchiveStateService` (the chosen range, the limit choice, the messages); the graph cards (`ArchiveGraphBase`, `ArchiveTemperatureGraphComponent`, `ArchivePressureGraphComponent`) each keep their own zoom (the + and - buttons, the wheel around the cursor and a drag change only that graph; there is no back button, and zooming out stops at the chosen range) and each ask `GET /api/archive/samples` for their visible part after a 200 ms pause with a point budget of 2000. A bucket is drawn from its lowest to its highest value (`core/archive-points.ts`).
- Stale marker: the backend keeps the last sample while the device is silent, so the UI dims the numbers and says "stale" when no new sample arrived for three acquisition intervals.
- The UI loads the limits (sensor ranges, rate range, graph windows) from `GET /api/settings`, so it never repeats them; input is checked first in the UI with the backend's wording, and the backend checks again.
- Live window: dropdown 30 min, 1 h (default), 3 h. Zoom in and out on the live graph (on the buffer) and on the archive graph (re-queries the zoomed range).
- Alarm indicator: a buzzer icon in the alarm pop-up (top right, under the top bar) while an alarm is active and not yet confirmed with OK, with no sound; the Alarms card on the Live tab shows only the 24 hour history. It is red because it means out of range. The icon is the only buzzer: the software never sends `set buzzer on|off` to the device (confirmed 02-Dec-2026).
- Graph library: **ECharts 6** (decision D2, Phase 4), imported piece by piece (line chart, grid, tooltip, mark lines, inside zoom, canvas renderer). Reasons: threshold lines and zoom are built in, it copes with the point counts, and it needs no wrapper package.
- Colour tokens as CSS variables; green and red only for in-range and out-of-range meaning.
- Every control has a friendly tooltip; disabled controls say why. UI validates (numeric, range, low < high) with plain-word messages; backend validates again.

## 9. Cross-cutting
- **Logging:** Serilog, rolling daily file (a console sink only in development), source context; the repeated polls (`get temperature`, `get pressure`) and their replies at Debug, every other command and reply (mode, manual values) and every settings change (thresholds, rate, graph window) at Information, connect/alarms/errors at Information/Warning/Error; no secrets. `Logging:MinimumLevel` (default Information) switches the polls on with `Debug` (changed in Phase 5, because FR-LOG-03 was not met before).
- **Config:** `appsettings.json` (host), `settings.json` (user settings), secrets (database).
- **Security:** localhost only; commands built only through `IDeviceProtocol` (no raw UI text goes to the port).
- **Code comments:** PDF Appendix 1 class and function headers on every C# file; same style in TypeScript.

## 10. Testing (MSTest)
Core logic (converter, alarm engine, validator); protocol (parse good and bad lines, format every command); settings (save, load, missing, corrupt, reset); services with `MockDevice` (connect, mode change and read-back, alarms from backend thresholds, polling and timeouts); repositories (in-memory or LocalDB). Frontend tests only if time allows. Final acceptance uses the checklist in `requirements-full.md` section 11.

## 11. Open design points
| # | Point | Decide by |
|---|---|---|
| D1 | .NET and Angular versions. **Resolved (02-Dec-2026):** .NET 10 and Angular 22; database `Monitor` on `.\SQLEXPRESS` (see specs.md, "Development environment") | Closed |
| D2 | Graph library. **Resolved (02-Dec-2026):** ECharts 6 (see section 8) | Closed |
| D4 | ~~Calibration data fields~~ Removed: calibration is out of scope (02-Dec-2026) | Closed |
| D6 | Pressure range: confirm with the firmware or simulator | Phase 5 |
| D7 | Reply routing. **Resolved (02-Dec-2026):** the device is polled and never pushes readings, so there is one request in flight at a time; the reply is the next ACK or RSP line, with a timeout. NOTIFY lines (none seen so far) are logged and ignored. | Closed |
