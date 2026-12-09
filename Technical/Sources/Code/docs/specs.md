# Specs - Team A1 Temperature and Pressure Monitor (PC software)

Draft v0.1, 01-Dec-2026. Source: the project PDF. Detail: `requirements-full.md`. Plan: `phases.md`. Design: `design.md`.
**M** = must, **S** = should. Numbers in brackets are PDF items (1.a to 1.q, FW = firmware section).

## Purpose and architecture
PC software to connect to a monitoring device (BMP280 pressure, PT1000 temperature) over USB-UART, configure it, show live and archived data, raise alarms and store everything. The firmware is out of scope; a simulator stands in for it.
- **Backend:** ASP.NET Core. Owns serial port, acquisition, alarms, SQL Server, settings JSON, Serilog.
- **Frontend:** Angular. Receives live data from the backend over SignalR.
- **Device access:** behind `ISerialDevice`. The real serial port is always used; the former `MockDevice` is now only a test double.
- **Config source:** only the mode lives on the device, and the mode after every connect is Runtime: on connect the app reads the mode (`get mode`) and, if the device is still in Simulation, switches it to Runtime (`set runtimeMode`). The thresholds, the acquisition rate and the other settings live in the JSON file and are applied by the backend (the simulator cannot set or read thresholds).
- **Run mode:** one process. The backend also serves the built Angular app.

## Requirements

**Connection**
- M Set COM port, baud, data bits, parity, stop bits; list and refresh ports [1.a]
- M Connect / disconnect with a visible status; handle a lost port without crashing [1.b]

**Modes**
- M Set mode Runtime or Simulation and show the device's real mode [1.f]
- (Calibration mode: removed from scope on 02-Dec-2026; it stays a firmware matter.)

**Acquisition**
- M Temperature (°C) and pressure (hPa) acquired continuously; default every 1 s [1.g]
- M User can set the acquisition rate, 1 to 5 s [1.j]
- M Reject bad data lines, log them, keep running

**Thresholds**
- M Low and high limit for temperature [1.c] and for pressure [1.h]
- M Validate input (numeric, inside the sensor range, low < high) [1.n]
- M Thresholds are **backend-only** (decision 02-Dec-2026): the user sets them in the app, they are saved in settings.json and the backend raises an alarm whenever a value that arrives over the serial port is below the low or above the high limit. They are never sent to the device, because the simulator cannot set or read them.

**Alarms**
- M Alarm when a value is outside its range, with clear text and cause; clears when back in range [1.d]
- M Alarm history stored (time, quantity, value, limit) [1.o]
- M A buzzer icon appears on screen while a value is outside its range; no audible sound [1.d]. **Confirmed 02-Dec-2026:** the on-screen icon only. The software does not send `set buzzer on|off` to the device.
- M **Confirmed 02-Dec-2026:** an alarm starts when a value is below the low limit or above the high limit (both limits are set by the user), and the alarm record says which one (type Low or High).
- S Press OK on an alarm pop-up to hide it (the alarm stays in the history)

**Graphs**
- M Live temperature graph (X time, Y °C) and live pressure graph (X time, Y hPa) [1.e, 1.h, 1.l]
- M Green inside the thresholds, red outside; show threshold lines [1.m]
- M View archived data for a chosen date and time range as a graph [1.k]
- M Archive colouring: the user chooses the current thresholds or the thresholds that were active when each sample was stored [1.k, 1.m]
- M Live window chosen from a dropdown on each graph card, before its + button: 30 min, 1 h (default), 3 h; the two graphs have their own windows, saved separately
- M Zoom in and out on graphs; zooming in shows finer time detail; each graph has its own zoom in, zoom out and Back to live buttons, and the mouse wheel zooms the graph under the cursor anywhere inside it; the buttons and the wheel at the right edge of the graph stay live (the right edge stays at now and slides with the clock), the wheel elsewhere in the graph zooms around the time under the cursor and freezes the view
- S Hover shows exact value and time

**Simulation input**
- M In Simulation mode, set manual temperature and pressure on the firmware with the Set button, validated [1.i]. There is no Simulation tab: while the device is connected and in Simulation mode, the "Simulation input" card appears at the top of the Live tab's right column, above the Current values card, and stays after Set so the values can be changed; in Runtime mode the card is gone. The backend holds the sent values until the user switches back to Runtime mode: the live view and the alarms use them, while the stored samples keep the values read from the device.

**Calibration:** removed from scope on 02-Dec-2026 (firmware only). The software sends no calibration commands and has no calibration screens or tables.

**Configuration**
- M Built-in defaults; reset to defaults with a confirmation [1.n]; a reset keeps the port settings (they are hardware, not a preference) and restores the limits, the reading rate and the two graph windows
- M Mode is written to the device and read back (`set runtimeMode` or `set simulationMode`, then `get mode`); the other settings are applied by the backend, since the device has no commands for them [1.n]
- M Save settings to a JSON file and load them automatically on start [1.p, 2.b]
- M Missing or corrupt settings file: start with defaults, warn the user

**Storage and logging**
- M Save every sample in MS SQL Server [1.o]; also alarms
- S If the database is down, live view continues and a warning is shown (samples during the outage are not saved)
- M Serilog in all C# projects, rolling file [1.q]

## Non-functional
- Friendly UI: pleasant colours (green/red only for in-range/out-of-range), sensible layout, informative tooltips, remembers last session [2.b]
- Starts fast (UI in about 3 s) and closes cleanly (port released, logs flushed) [2.b]
- No spelling or grammar mistakes on screen or in documents [2.b]
- Every source file has class and function headers in the PDF's Appendix 1 style [2.a]
- Validate input in the UI and again in the backend; backend listens on localhost only
- Unit tests with MSTest; Git on GitLab; time in Redmine; Claude for docs and code review [3, 4]
- Documents: requirements, design, code review, interface, milestone plan, unit tests, release note [3]

## Defaults (to confirm)
| Setting | Default |
|---|---|
| Acquisition rate | 1 s (allowed 1 to 5 s) |
| Live graph windows (temperature graph and pressure graph, each) | 1 h (options 30 min, 1 h, 3 h) |
| Temperature low / high | 21 °C / 29 °C (changed 09-Dec-2026 from 15 / 50 °C) |
| Pressure low / high | 450 hPa / 850 hPa (changed 09-Dec-2026 from 300 / 1100 hPa) |
| Mode | Runtime |
| Baud rate | 9600 (the simulator default; to confirm) |

## Serial protocol (REAL CLI, from `Head start project_A1_CLI Document.xlsx - Sheet1.pdf`, received 02-Dec-2026)
The old placeholder (`DATA,...` pushed every second, `SET TEMP_LOW`, `GET CFG`) is **obsolete**. Commands and responses are ASCII lines ended by **CR only**. The device never pushes readings: the backend **polls**. Only the protocol adapter (`IDeviceProtocol`) changes.

**Set commands** (reply `ACK <code>`; code 0 ok, 1 invalid argument, 2 invalid command, 3 cannot be processed in the current mode): `set runtimeMode`, `set simulationMode`, `set calibrationMode`, `set calibrationValue`, `set pressure <v> [unit]`, `set temperature <v> [unit]`, `set temperatureThreshold <v> [unit]`, `set pressureThreshold <v> [unit]`, `set temperatureUnit C|F`, `set pressureUnit psi|mbar`, `set calibrationReset`, `set buzzer on|off`. The four numeric commands take a floating point value. The unit is optional and defaults to the current unit.

**Get commands** (reply `RSP ...`): `get mode` gives `RSP RUNTIMEMODE|SIMULATIONMODE|CALIBRATIONMODE`; `get temperature [unit]` gives `RSP <t> <C|F>`; `get pressure [unit]` gives `RSP <p> <PSI|MBAR>`; `get temperatureUnit`, `get pressureUnit`; `get temperatureThreshold [unit]`, `get pressureThreshold [unit]`; `get calibrationSlope`, `get calibrationIntercept`; `get alarmStatus` gives `RSP TMP <0|1> PRS <0|1> SYS_ERROR <0|1>`.

**Notifications** (sent by the device when the state changes): `NOTIFY PRS <0|1>`, `NOTIFY TMP <0|1>`, `NOTIFY SYS_ERROR <0|1>`.

**Simulator** (`simulator_a1.exe`, a Tkinter app, "Hardware Simulator"): it opens one COM port (default 9600 baud) and the main app uses the paired port, so a virtual COM pair is needed. It has sine, square and constant wave generators for temperature and pressure, and starts in Simulation mode at 25 C and 400 hPa.

**Decisions (02-Dec-2026):** the pressure unit is **mbar** (same value as hPa). **Thresholds are backend-only** (low and high, saved in settings.json, checked by the backend on every polled sample; they replace the earlier idea of a device high limit, which this simulator cannot do). The software does not send `set ...Threshold` or `get ...Threshold` and does not use the device's own alarm flags for its alarms. The acquisition rate (1 to 5 s) is the backend polling interval. 4-20 mA is computed in the backend (no CLI command).

**Observed on the real simulator (02-Dec-2026, over the HHD pair: simulator on COM14, backend side on COM15, 9600 8N1).** Receiving data works. The simulator differs from the CLI document:
- **Line ends:** every reply ends with **CR CR LF**, not CR. The serial adapter must split on CR and LF and skip empty lines. The simulator accepted commands ended with a single CR.
- **Latency:** the first byte of a reply arrives after about 80 to 115 ms. One poll of temperature plus pressure takes about 0.2 s.
- **Mode words:** `get mode` answers `RSP RUNTIME` or `RSP SIMULATION` (not `RUNTIMEMODE` or `SIMULATIONMODE`). The parser accepts both forms. `CALIBRATION` was not tested.
- **Units:** `get pressure` answers `RSP 400.00 hPa` with the default unit, `MBAR` when `mbar` is given in the command, and `get pressureUnit` answers `hPa` after `set pressureUnit mbar`. The software uses only Celsius and mbar (no unit conversion, removed 07-Dec-2026): the parser accepts `C` for temperature and `hPa` or `MBAR` for pressure, and refuses any other unit (`F`, `PSI`), so that reading is skipped. Since 07-Dec-2026 such a reply is reported as its own error (`DeviceUnitException`), and the log warning names the unit that was sent and the unit that is accepted, for example "The device sent the temperature in F, but the software accepts only C. Please set the temperature unit of the device to C." Like any reply that is not understood, it does not count towards marking the device as not answering. The simulator does not check units in `set` (`set temperature 23 K` gives `ACK 0`).
- **Errors:** an unknown `get` gives `RSP ERROR` (not an ACK); an unknown command such as `hello` gives `ACK 2`; a bad number gives `ACK 1`; `set temperature` or `set pressure` in Runtime mode gives `ACK 3`. The simulator does not check the sensor range (it accepted 100 hPa), so the backend must.
- **Alarm flags:** `get alarmStatus` works and its flags follow the window shown in the simulator's Thresholds panel (temperature 20 to 30 C, pressure 400 to 900 hPa). The application does not use these flags (see the decision below).
- **Thresholds cannot be set or read through the CLI in this build.** `set temperatureThreshold` and `set pressureThreshold` always answer `ACK 2` (also with a unit, and in both modes). `get temperatureThreshold` and `get pressureThreshold` return the **current temperature or pressure**, not a limit. The limits in the Thresholds panel are display only. The file `storage_a3.json` (`tags`, `temp_threshold` 15.0, `mode`) did not change during the tests.
- **No `NOTIFY` line was seen** after a manual value crossed a limit in Simulation mode (checked for 2.5 s). Alarms must be read with `get alarmStatus` or decided in the backend. Wave-driven crossings were tested in Phase 5 (below): still no `NOTIFY` line.
- The files `simulator_a1.exe` and `storage_a3.json` have timestamps from July 2025. The exe is byte-identical to the first copy that was received (same SHA-256).
- HHD bridged ports may not enforce the baud rate, so 9600 8N1 is working but not proven to be required.

**Phase 5 findings (02-Dec-2026, real simulator over the HHD pair, backend with `Device__Type=SerialPort`):**
- **Waves:** in Runtime mode the simulator's Sine wave goes 20 to 30 C and 400 to 900 hPa (one cycle about 20 s with the panel's defaults); the Square wave switches between the high and low value every half period (30 s with a 60 s period). With the user's limits set inside that range (22 to 28 C, 500 to 800 mbar) the backend raised and ended alarms correctly: every stored `TemperatureInRange` and `PressureInRange` flag agreed with the limits stored on the same row, each alarm row has a start and an end, and the cause (Low or High) was right.
- **Simulation mode and running waves:** `set temperature` stops the temperature wave and holds the value, but a running pressure wave keeps overwriting a manual `set pressure` (the simulator answers `ACK 0` and then still reports the wave value). The Start and Stop wave buttons are disabled while the simulator is in Simulation mode. Since 03-Dec-2026 the backend holds the manual values (`HeldSimulation`) until the user switches back to Runtime mode, so the live view and the alarms keep the sent values even while a wave runs; the stored `Samples` rows keep what the simulator reports, and the simulator's own display still shows its wave. The running wave is simulator behaviour, not an application fault.
- **Manual input and sensor range:** input in Runtime mode is refused (`ACK 3`, shown as "That is not possible in the current mode of the device"); input outside the sensor range is refused by the backend before it reaches the device.
- **Alarms and disconnect:** a disconnect (by the user or a lost port) ends every active alarm at once. The alarm engine keeps its alarms in memory only, so when the backend starts it also ends every stored alarm that has no end time (one that was active when the backend stopped or crashed), at the time of the last stored sample; otherwise such a row would show "(active)" in the history for ever.
- **Silent simulator (Disconnect clicked in the simulator while the app stays connected):** the port stays open, so at first the status stays "Connected". Each poll times out after 1 s and is skipped and logged. Changed 04-Dec-2026: after 5 readings in a row that got no reply at all, that is timeouts (`AcquisitionOptions.FailuresBeforeNoAnswer`; a refusal or a line that is not understood shows that the device is alive, is only logged and resets the count, so the held simulation values stay) the backend marks the device as not answering (`DeviceSessionService.MarkDeviceSilentAsync`): the connection and the port stay open (Disconnect still works), `ConnectionStatus.DeviceAnswering` is false, the mode is Unknown, open alarms are closed and the numbers are cleared, and the status shows DISCONNECTED (no notice). From then on the loop probes once per cycle with `get mode` (`TryRestoreDeviceAsync`, Debug log only). When the simulator answers again, the same handshake as a connect runs (a device in Simulation mode is set to Runtime), the status shows CONNECTED and acquisition resumes by itself, with no action in the app. Mode changes and simulation input are refused while the device is silent. No rows are stored while it is silent. A cable that is really unplugged is different: Windows drops the port, the connection closes and the user connects again.
- **Database:** during the run 1260 sample rows were stored with `TimestampUtc` (the time the backend received the reading), strictly increasing and about 1 s apart (3 s while the rate was set to 3 s); alarms were stored with `StartUtc` and `EndUtc`.
- **Restart:** after restarting the backend the saved limits, rate and port come back, and Connect with no body uses the saved parameters and reads the device's real mode (the device was in Simulation mode and the screen showed Simulation).
- **Logging (FR-LOG-03):** the polled commands and replies are written at Debug level and every other command (mode, manual values) at Information level; threshold, rate and graph window changes are logged at Information. Set `Logging:MinimumLevel` (environment variable `Logging__MinimumLevel=Debug`) to also log the polls. The log is `%APPDATA%\A1Monitor\logs\monitor-<date>.log` (local time stamps).
- **Not proven:** the serial settings (HHD ports ignore the baud rate, so 9600 8N1 works but is not proven to be required) and pulling a real USB cable (a write error should give the Error status; only the silent case was tried).

**Calibration:** the CLI lists `set calibrationMode`, `set calibrationValue`, `set calibrationReset`, `get calibrationSlope` and `get calibrationIntercept`, but calibration is **out of scope** (02-Dec-2026), so the software does not use them.

**Open (to confirm):** serial settings (9600 8N1 works on the virtual pair; the user will come back to it); polling is the only way to read values (confirmed: no pushed readings were seen). The thresholds question is **closed** (backend-only, 02-Dec-2026). Still to find out from the simulator owner, not blocking: whether the firmware has working threshold commands, and whether it sends `NOTIFY` lines. **Decision (02-Dec-2026):** the software's own alarm is the single source of truth. The simulator's Thresholds panel (20 to 30 C, 400 to 900 hPa) only shows the range of values the simulator produces; it is not a limit for the application, and the device's `get alarmStatus` flags are neither polled nor shown. The thresholds are always the ones the user enters.

## Development environment (decided and checked 02-Dec-2026)
| Item | Decision / state |
|---|---|
| .NET | .NET 10 (SDK 10.0.403, LTS). EF Core packages must be 10.x. The global `dotnet-ef` tool is 10.0.15 (replaced the 11.0.0 tool on 02-Dec). |
| Angular | Angular 22 (CLI 22.2.6), Node.js 26.13.0, npm 11.20.0. If `ng` has trouble with Node 26, fall back to an LTS Node. |
| Database | SQL Server 2025 Express, instance `.\SQLEXPRESS`, Windows authentication, database name **Monitor**. TCP/IP is disabled; shared memory is enough on one PC. |
| Connection string | `Server=.\SQLEXPRESS;Database=Monitor;Integrated Security=True;TrustServerCertificate=True` (user secrets only, never in source control). |
| SQL permission | The developer login has `dbcreator` (granted by the `admin` account, which owns the SQL sysadmin role). Create and drop of a test database was checked. |
| Virtual COM port | HHD Virtual Serial Port Tools is installed and the pair is created: **COM14 for the simulator, COM15 for the backend** (the com0com driver failed with Code 52 on Windows 11 and should be removed). |
| Simulator files | `simulator/simulator_a1.exe`, `simulator/storage_a3.json` and the CLI PDF are kept in `simulator/` and are **not committed** (decided 02-Dec). |
| Repository | `origin` = `http://tismotrainees.tismotech.in/software_headstart_2026/project_basil.git` since 02-Dec (the old `basiljoshua/trainingproj.git` is no longer used). `main` there is **protected**: work is pushed to the branch `basil-restructure` with `git push origin main:basil-restructure` (a plain `git push` is refused because the branch names differ) and the supervisor merges it into `main` by merge request (**pending**). Tags `phase-1` to `phase-5` are on the remote. Last pushed commit: `44b1636`. |
| Folder structure | The repository root has the company layout: `Client Provided`, `Project Management`, `Quality Assurance`, `Technical` (each with its sub-folders; a `.gitkeep` keeps empty ones). Code and its docs live in `Technical/Sources/Code` (open VS Code and Claude Code there). Of `simulator/` only `.gitkeep` is tracked. **Temporary duplicates** (the user removes them later): `Technical/Design/Design-Document.md` = `docs/design.md` and `Technical/Requirements/requirements-document.md` = `docs/requirements-full.md`; keep them in step until then. |
| How to run | From `Technical/Sources/Code`: backend `dotnet run --project backend/src/A1.Monitor.Api` (the launch profile sets the Development environment, which the user secrets need; started any other way the app exits with code 1 and prints nothing). It always uses the real serial port (the mock device was removed on 04-Dec-2026). Frontend: `npm start` in `frontend/` (proxy to the backend). Backend `http://localhost:5034`, UI `http://localhost:4200`. Tests: `dotnet test backend/A1.Monitor.sln` (384) and `npm test` in `frontend/` (72). Settings and logs: `%APPDATA%\A1Monitor`. With the simulator: start `simulator_a1.exe` on COM14, connect the app to COM15. |
| Known problem | After the folders were moved, `ng serve` failed with 46 errors (TS4114, TS4115) inside `node_modules/rxjs/src`: `node_modules/rxjs/dist/types/operators/index.d.ts` had been rewritten (most likely by VS Code "update imports on file move"; the cause is not proven). Fix: delete `node_modules` and `.angular`, then run `npm ci`. Prevention: set the VS Code setting `typescript.updateImportsOnFileMove.enabled` to `never`. |
| Other tools | Git 2.56, VS Code 1.143, winget. SSMS or the VS Code mssql extension is optional for browsing tables. NuGet and npm feeds are reachable. |
| Deferred | Word (for the `.docx` documents), the Tismo templates and the Redmine project are not needed now (decided 02-Dec). |
| Account note | The developer account is not a local administrator. Driver installs and SQL role changes need the `admin` account. |

## Backend foundation (Phase 2, built 02-Dec-2026)
- **Layout:** `backend/A1.Monitor.sln` with `src/A1.Monitor.Core` (no dependencies), `src/A1.Monitor.Infrastructure`, `src/A1.Monitor.Api`, `tests/A1.Monitor.Tests` (MSTest 4).
- **Sensor ranges used for validation (provisional, decided by the software team, please confirm):** temperature -50 to 150 C (a working range for the PT1000; the requirements give none), pressure 300 to 1100 mbar (BMP280), rate 1 to 5 s. They are constants in `SensorLimits` (Core).
- **Defaults implemented:** rate 1 s, temperature 21 / 29 C, pressure 450 / 850 mbar (since 09-Dec-2026; they were 15 / 50 C and 300 / 1100 mbar), graph windows 60 min, serial 9600 8N1.
- **Settings file:** `%APPDATA%\A1Monitor\settings.json`, camelCase, enums as text, atomic write; a missing file is a normal first run, a corrupt or invalid file gives the defaults and a warning.
- **Connection string:** user secrets key `ConnectionStrings:Monitor` (or the environment variable `ConnectionStrings__Monitor`). Set it with `dotnet user-secrets set "ConnectionStrings:Monitor" "<value>" --project backend/src/A1.Monitor.Api`.
- **Commands:** build `dotnet build backend`; test `dotnet test backend`; new migration `dotnet ef migrations add <Name> --project backend/src/A1.Monitor.Infrastructure --startup-project backend/src/A1.Monitor.Api --output-dir Data/Migrations`; apply `dotnet ef database update` with the same projects. The backend also migrates at start-up. Run `dotnet run --project backend/src/A1.Monitor.Api` (set `ASPNETCORE_ENVIRONMENT=Development` to load user secrets).
- **Device contract:** `ISerialDevice` moves whole lines without the terminator (the adapter adds and removes CR). `IDeviceProtocol` builds commands (always with an explicit unit) and parses ACK, RSP and NOTIFY lines; bad lines become `InvalidMessage` and never throw. `MockDevice` speaks the same CLI. Request and reply matching (design point D7) is Phase 3.

## Backend services and API (Phase 3, built 02-Dec-2026)
- **Run it:** `dotnet run --project backend/src/A1.Monitor.Api` with `ASPNETCORE_ENVIRONMENT=Development` (loads the user secrets). It listens on `http://localhost:5034` only. The device is always `SerialPort` (the real port, for the simulator or the hardware); the `Device:Type` setting and the built-in mock were removed on 04-Dec-2026. The automated API tests replace the serial device with the `MockDevice` test double. `Device:ReplyTimeoutMs` (default 1000) is the wait for a reply. `Acquisition:Enabled=false` switches the polling loop off (tests only).
- **Development helpers (Development only):** the test page `http://localhost:5034/dev/live.html` (connect, mode, simulation input, thresholds, live values, alarms, event log; it uses a copy of the MIT-licensed SignalR browser client from `wwwroot/dev`) and the OpenAPI document `http://localhost:5034/openapi/v1.json`.
- **The loop:** every acquisition interval (1 to 5 s) the backend sends `get temperature C` and `get pressure mbar`, builds the sample, checks the user's thresholds (alarm below the low or above the high limit, record says which), pushes the sample and alarm changes over SignalR, then saves them. Alarm rows are saved first, the sample is pushed before it is saved. Saves have a 2 s timeout; while the database is down the live view and the alarms continue, the user gets one warning, and saving is retried every 10 s. A bad or missing reading is logged and skipped; after 5 in a row the user is told once. Closing the connection closes the open alarms.
- **Connect:** opens the port, asks `get mode` (a device that is still in Simulation is switched to Runtime with `set runtimeMode`), saves the port settings and the mode only after the device answered. A failed connect leaves an Error status with a friendly message and can be retried. A lost connection (write error) closes the port, sets the Error status, closes the alarms and does not stop the application.
- **Archive:** `GET /api/archive/samples` returns at most about `maxPoints` points (10 to 20000, default 5000), in time buckets with minimum, average and maximum, colour decided in the backend (`stored` or `current` limits) and a `simulation` flag (true when any sample of the bucket had `ManualValues`, that is the manual simulation values were in use, from Set in Simulation mode until Runtime mode; the live graphs shade the simulation period from it after a reload). A range with more than 500 000 samples (about five days at 1 s) is refused with a friendly message.
- **Interface:** routes, SignalR events and error codes are listed in `design.md`, section 7.
- **Tests:** 384 MSTest tests (380 at the end of Phase 3, one added in Phase 4 and three in Phase 5 for the log) covering Core logic, protocol, mock device, services with fakes, repositories on an in-memory database, the API through an in-memory host, SignalR events, error answers and the log entries. The in-memory database proves query logic only; SQL Server itself was proved by the migration and a live run.

## Frontend (Phase 4, built 02-Dec-2026)
- **Project:** `frontend/` (Angular 22, zoneless, signals, no router, Vitest). Graphs: ECharts 6. Date and time picker of the Archive card: flatpickr 4.6.13 (MIT). Live data: `@microsoft/signalr` 10.0.0. Both pinned exactly in `package.json`.
- **Run it (development):** start the backend (`dotnet run --project backend/src/A1.Monitor.Api`, Development environment), then in `frontend/` run `npm install` once and `npm start`, and open `http://localhost:4200`. The dev server proxies `/api` and `/hubs` to the backend on port 5034 (`proxy.conf.json`), so there is no CORS to configure. Tests: `npm test`. Production build: `npm run build` (output in `frontend/dist`; the backend will serve it in Phase 6).
- **Screens:** top bar (the title "Pressure and Temperature Monitor", a Port Settings button, Connect or Disconnect and, together at the right end, the mode switch (Runtime, Simulation) and just after it the status chip; the port, Refresh, baud rate and the other serial settings are in the Port Settings panel, closed on load, and the button stays but is disabled while connected, with the tooltip "Go to settings to see the port settings"); notices; an alarm shows as a pop-up box at the top right, over the page, with an OK button, directly under the top bar at the right end (it never moves the page); tabs **Live** (two live graph cards titled "Temperature vs Time" and "Pressure vs Time" that fill the window height, with, in each card header, that graph's own "Show the last" window dropdown and, after it, its own zoom in, zoom out and Back to live buttons; the mouse wheel zooms that graph in and out around the cursor; the Simulation input card (only in Simulation mode), current values, limits and reading rate, the Alarms card, which shows only the 24 hour history because active alarms already pop up with the buzzer icon), **Archive** (built 03-Dec-2026: date and time fields in the local time of the PC and the quick ranges last 6 hours and last 24 hours (the tab opens on the last hour the first time; since 08-Dec-2026 the range, the limit choice, the zoom and the loaded graphs are kept when the user leaves the tab and comes back); the start cannot be before 1 December 2026, 00:00 local time (the date fields grey earlier days, the screen shows a plain message, and the backend refuses an earlier `from` with the same message); the end cannot be later than the current moment (the fields grey later times, a later end that is typed or picked is replaced by the current time at once with a plain message, and the backend refuses an end that is more than one minute ahead of its clock with "The end date and time cannot be in the future."); From, To and Show are in three rows; the user chooses whether the colours use the limits at the time of storing or the current limits; laid out like the Live tab, with the two stacked graphs "Temperature vs Time" and "Pressure vs Time" in the first column (they share the window height) and the range panel in the second column (below the graphs on a narrow window), with green and red from the backend's flags and the two dashed limit lines (straight when one pair of limits applies to the range, dashed steps that follow the limits of the time of storing when they changed in the range); the period of the manual simulation values (from Set in Simulation mode until Runtime mode) is shaded with a slightly darker neutral area behind the line, and a subtle footer line under the two graphs says "Darker shade: simulation period" (changed 04-Dec-2026, replacing the Simulation start and end lines); there is no text about the number of readings or the limits under the graph titles, only a short message when a view holds no readings; each graph is its own component with its own + and - buttons and its own zoom, like the Live graphs (no back button; zooming out stops at the chosen range), and zooming, the mouse wheel around the cursor and dragging re-query the backend for the visible part with a point budget of 2000, so a shorter range shows finer detail; while "the current limits" is chosen, the Limits card of the Live tab (without the reading rate) appears below the Archive card, and its Apply saves the real limits and colours the archive again; the Limits card has no Undo button on either tab; a bucket is drawn from its lowest to its highest value so short peaks stay visible; a refused range or a database that is down is shown in plain words). There is no Settings tab (removed 09-Dec-2026, it only repeated controls found elsewhere): the graph windows are the "Show the last" drop-down on each live graph card; the port settings are in the Port Settings panel at the top, which also opens while connected, read-only, with the line "Connected. Disconnect to change the port settings."; Reset to defaults (with a confirmation dialog) is at the bottom of the Limits card on the Live tab (not on the Archive tab's copy of the card); a settings file that was missing or damaged is reported as a Warning notice under the top bar on every tab.
- **Behaviour:** the saved settings come back on start; limits are checked in plain words in the UI (with the sensor ranges that the backend sends) and again in the backend; the backend's friendly messages are shown when it refuses; every control has a tooltip and a disabled control says why; the numbers dim and say "stale" when no new reading arrived for three intervals; when the backend is not running a banner says so and the page recovers by itself.
- **Colours:** green means in range and red means out of range, and nothing else. The connection status uses blue, grey and amber, form problems use amber, the threshold lines are grey dashes without text. The alarm pop-up and the buzzer icon are red because they mean out of range. Text colours were chosen for a contrast of at least 4.5 : 1.
- **Tests:** 72 Vitest unit tests (pure logic and services; the chart component needs a canvas and is checked in a real browser instead).

## Open questions
1. ~~SQL Server instance, authentication, database name~~ (decided 02-Dec: see "Development environment"). 2. ~~.NET and Angular versions~~ (decided 02-Dec: .NET 10, Angular 22). 3. Defaults above. 4. Hysteresis near limits (proposed: none)? 5. Tismo templates and Redmine project (deferred, not needed now). 6. ~~GitLab URL~~ (decided 02-Dec: the existing `origin` remote, `http://tismotrainees.tismotech.in/basiljoshua/trainingproj.git`). 7. Confirm the pressure range with the firmware or simulator (the PDF's 400-900 hPa is only an example). 8. Pressure graph added because 1.g/1.h need it, though the PDF names only temperature on the Y axis.
