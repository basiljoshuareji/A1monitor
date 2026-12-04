# Phase Plan - Team A1 Temperature and Pressure Monitor (Software)

**Deadline:** project review before the board on **Tue 08-Dec-2026**
**Target finish:** **Sat 05-Dec-2026**. Mon 07-Dec-2026 is buffer, polish and rehearsal only.
**Working days:** Tue 01, Wed 02, Thu 03, Fri 04, Sat 05, Mon 07 December 2026.

## Ground rules

1. **The day is a target, not a gate.** When a phase finishes early we start the next one at once. Time saved is kept for code review and for learning the code.
2. **Every phase ends with a push to GitLab** (commit and a tag, for example `phase-1`). Since 02-Dec `main` on the new repository is protected: push to the branch `basil-restructure` (`git push origin main:basil-restructure`); the supervisor merges it into `main`.
3. **Simulator.** The simulator and the CLI document arrived on 02-Dec. The serial protocol lives in a single adapter (`ISerialDevice` plus `IDeviceProtocol`). `MockDevice` was used first and speaks the same CLI (removed from the application on 04-Dec-2026; it is now only a test double), and `SerialPortDevice` was verified against the simulator in **Phase 5** (it needs the HHD virtual COM pair).
4. Every C# file uses the class and function header templates from the PDF (Appendix 1). Serilog is the only logging framework.
5. Unit tests (MSTest) are written together with the code from Phase 2 onward, and completed in Phase 7.

## Status and next steps (end of Wed 02-Dec-2026)

**Ahead of plan:** Phases 1 to 5 are done, committed and tagged (`phase-1` to `phase-5`); the plan had Phase 5 on 04 to 05-Dec.

**Done on 02-Dec, after Phase 5:**
- The repository moved to `project_basil.git` and now has the company folder layout; the code is in `Technical/Sources/Code` (details: specs.md, "Development environment").
- Pushed to the branch `basil-restructure` (last commit `44b1636`), tags on the remote. The merge request into `main` is with the supervisor (pending).
- Checked again from the new location: backend 384 tests and frontend 72 tests pass; the app ran against the simulator on the real serial port (COM15), live values arrived and were stored. One problem found and fixed (rxjs files in `node_modules` rewritten, fix `npm ci`; specs.md, "Known problem").

**Next (Thu 03-Dec): Phase 6** - Archive tab (date and time range, graph, green and red colouring), polish and hardening (see Phase 6 below).

**Open items:**
- The user confirms the serial settings (9600 8N1 is assumed) and a pulled USB cable is still untested.
- The simulator files are untracked on purpose; adding them to `.gitignore` is optional (offered, not decided).
- The duplicate design and requirements documents in `Technical/Design` and `Technical/Requirements` are removed by the user later.
- CLAUDE.md and README.md live in `Technical/Sources/Code`; start every session there.

## Phase overview

| Phase | Target day | Theme | Simulator needed? |
|---|---|---|---|
| 1 | Tue 01-Dec | Specs, Requirements and Design documents, repository | No |
| 2 | Wed 02-Dec | Backend foundation | No (mock) |
| 3 | Thu 03-Dec | Backend services and API | No (mock) |
| 4 | Thu 03-Dec to Fri 04-Dec | Angular UI core | No (mock) |
| 5 | Fri 04-Dec to Sat 05-Dec | Simulator integration (**gate**) | **Mandatory** |
| 6 | Sat 05-Dec | Archive, polish and hardening | Recommended, not blocking |
| 7 | Sat 05-Dec to Mon 07-Dec | Tests, remaining documents, release | No |

## Phase details

### Phase 1 - Specs, Requirements and Design documents, repository (must finish today)
- `docs/specs.md` (compact working requirements) and `docs/requirements-full.md` (long Requirements Document draft).
- `docs/phases.md` (this file).
- `docs/design.md` (Design Document draft): architecture, components, data model, sequence flows, device adapter, UI layout.
- Monorepo skeleton: `docs/`, `backend/`, `frontend/`, `simulator/`, `.gitignore`, `README.md`.
- `git init`, add the GitLab remote, first push. The remote is the existing `origin` (confirmed 02-Dec); the push waits for the user's agreement.
- **Exit check:** documents reviewed by the team, repository pushed and tagged `phase-1`.

### Phase 2 - Backend foundation
- .NET solution with projects for Core (domain and logic), Infrastructure (serial, database, settings) and Api, plus a test project.
- Serilog with a rolling file sink (console sink in development only).
- JSON settings service with defaults, validation, load, save and reset.
- MS SQL Server schema (database `Monitor`) with EF Core migrations for Sample and Alarm (Calibration removed from scope on 02-Dec).
- `ISerialDevice` interface and `MockDevice` (generates temperature and pressure, answers the real CLI commands).
- Real CLI protocol parser and formatter (`IDeviceProtocol`; the CLI document arrived on 02-Dec; polling model, CR line ends).
- Unit tests: settings, protocol parser and formatter.
- **Exit check:** solution builds, tests pass, database created by migration, mock produces samples. Tag `phase-2`.
- **Status (02-Dec-2026): built, waiting for the user's agreement to commit, tag and push.** The solution `backend/A1.Monitor.sln` builds with no warnings. 181 MSTest tests pass (converter, validator, settings store, CLI format and parse, mock device, protocol and mock together). The migration `InitialCreate` created the `Monitor` database on `.\SQLEXPRESS` with the Samples and Alarms tables. The Api starts on `http://localhost:5034` (loopback only), migrates, logs to `%APPDATA%\A1Monitor\logs\monitor-<date>.log` and answers `GET /api/health`. Not done in Phase 2 on purpose: the real `SerialPortDevice` and the HHD pair (Phase 3 and 5).

### Phase 3 - Backend services and API
- Serial port discovery, connect and disconnect (real `SerialPort` adapter shell plus mock).
- Mode switch (Runtime, Simulation): `set runtimeMode` or `set simulationMode`, then `get mode` read-back. The other settings are applied by the backend (the device has no commands for them).
- Acquisition loop that **polls** the device (`get temperature`, `get pressure`) at a configurable rate (1 to 5 s, validated), one exchange at a time with a timeout.
- Alarm engine with **backend-only thresholds** (low and high from settings.json; start, end, history). Nothing is sent to the device.
- Sample and alarm persistence (each sample stores the limits active at that time); archive query with down-sampling and a threshold mode (stored or current limits).
- REST API and SignalR hub (`sample`, `alarm`, `connectionState`, `modeChanged`, `configChanged`).
- Unit tests: alarm engine, rate handling, API contracts.
- **Exit check:** an API client (for example Swagger and a small SignalR test page) shows live mock data, alarms and stored samples. Tag `phase-3`.
- **Status (02-Dec-2026): built and checked live, waiting for the user's agreement to commit, tag and push.** 380 MSTest tests pass (three runs in a row). The exit check was done with the mock device against the real SQL Server: a Node SignalR client and the development test page in Edge received one `sample` event per second over a WebSocket; a value of 55 C above the 50 C limit started an alarm (saved in `Alarms`, pushed as `alarm`, shown with the buzzer icon) and 25 C ended it; samples were stored with the limits active at that time; the archive returned coloured, bucketed points. The test rows were deleted afterwards. The real `SerialPortDevice` was also run over the HHD pair (backend on COM15, a PowerShell stand-in on COM14 that answers like the simulator did in the 02-Dec probe, CR CR LF replies): connect, readings, mode, simulation input, an alarm, friendly errors for a missing port, a silent device (readings skipped, 504 for commands, automatic recovery) and a port that is released on disconnect all worked. The real `simulator_a1.exe` (on COM14, 9600) was then checked through the backend on the same day: connect, polled readings, mode switch and read-back, manual simulation input, alarms starting and ending against the user's thresholds, the backend's own range check, and the refusal in Runtime mode all worked, with no dropped lines and no NOTIFY lines in the log. **Not yet checked:** simulator waves (sine and square) driving alarms, and a USB cable being pulled (the virtual pair cannot simulate it; the code path is the write error that raises `ConnectionLost`, covered by the scripted-device tests). Swagger UI was not added: the OpenAPI document (`/openapi/v1.json`) and the test page (`/dev/live.html`), both Development only, serve as the API client.

### Phase 4 - Angular UI core
- Application shell, theme, layout (connection and mode on top, graphs centre, thresholds and alarms beside).
- Connection panel (ports, parameters, connect and disconnect, status).
- Live temperature and pressure graphs: time on X, green inside and red outside thresholds, threshold lines, window dropdown (30 min, 1 h, 3 h since 03-Dec-2026) and zoom in and out.
- A "stale" marker on the live values when no new sample has arrived for three acquisition intervals: the backend keeps the last sample while the device is silent (it only clears it on a disconnect), so the UI must compare the sample's `timestampUtc` with the clock.
- Threshold, rate and mode panels with validation and friendly tooltips.
- Alarm banner, buzzer icon (no sound) and alarm history.
- Settings auto-restore and reset to defaults.
- Simulation panel (manual temperature and pressure), built here because the backend was ready; Phase 5 verifies it against the simulator.
- **Exit check:** full live demo against the backend with actual simulator. Tag `phase-4`.
- **Status (02-Dec-2026): built, checked, committed, tagged `phase-4` and pushed.** The Angular 22 app is in `frontend/` (ECharts 6 for the graphs, SignalR for live data). 72 Vitest unit tests pass (buffer, down-sampling, series colouring, zoom, validation wording, alarm text, services) and the 381 backend tests still pass; the production bundle is 821 kB (229 kB transferred). After the first review (02-Dec-2026) the UI was changed: the mouse wheel zooms out as well as in (around the cursor, clamped at the live window), the two graphs are separate titled cards on one base class and fill the window height, the app is called "Pressure and Temperature Monitor", and the port settings moved into a "Port Settings" panel that is closed on load and disabled while connected; checked again in headless Edge against the mock device. The exit check was done in headless Edge, driven through the DevTools protocol, with the dev server proxying to the backend, **first against the mock device and then against the real `simulator_a1.exe`** (backend on `Device__Type=SerialPort`): connect, mode switch, a manual 55 C value starting an alarm (banner, red value, buzzer icon, history), acknowledge (banner goes, buzzer and history stay), limits refused in plain words and then saved (an alarm followed the new limit), zoom in and back to live, the reset dialog, disconnect, and no browser console errors. The page also copes with the backend being stopped (banner, then it recovers by itself about 5 s after the backend is back). The test data was deleted afterwards. **Not checked:** the simulator's sine and square waves, the Archive tab (Phase 6), and phone-width layouts (a desktop screen is assumed).

### Phase 5 - Simulator integration (GATE)
**The simulator (`simulator_a1.exe`) and the CLI document arrived on 02-Dec. This phase verifies the real serial path. It needs the HHD virtual COM pair (the simulator on one port, the backend on the other) and the confirmed serial settings (9600 8N1 assumed).**
- `SerialPortDevice` talks to the simulator through the real CLI protocol (adapter only; the protocol class is written in Phase 2).
- Verify connect, polled runtime data (`get temperature`, `get pressure`), mode write and read-back, the reply framing (CR CR LF) and the alarm behaviour against the backend thresholds. (The threshold commands and NOTIFY lines are not used: the simulator refuses the first and sent none of the second.)
- Already checked on 02-Dec over the HHD pair (COM14 simulator, COM15 backend side): by hand (specs.md, "Observed on the real simulator") and through the finished backend and `SerialPortDevice` (see the Phase 3 status). What remained (the waves driving alarms and a final run of the acceptance list) was done on 02-Dec; the serial settings are still to be confirmed by the user.
- Simulation mode: manual temperature and pressure input (`set temperature`, `set pressure`).
- Calibration is out of scope (removed 02-Dec): nothing to build or verify.
- **Exit check:** all device-dependent acceptance criteria pass against the simulator. Tag `phase-5`.
- **Status (02-Dec-2026): done, checked, committed and tagged `phase-5`.** (The repository then moved to `project_basil.git` and the code to `Technical/Sources/Code`; see CLAUDE.md.) Run against the real `simulator_a1.exe` (HHD pair, backend on `Device__Type=SerialPort`), with the user operating the simulator window. **Passed:** connect and disconnect (the port is released: COM15 can be opened again); the device's real mode read on connect and after a backend restart; polled temperature and pressure with the 4-20 mA value; Simulation mode with manual values (appear as the next sample once the waves are stopped); Runtime refusal and range refusal; alarms against the user's limits with the Sine and the Square wave (banner with cause, buzzer icon, red values and graph points, acknowledge, history, alarms close when the value returns); rate change (3 s between samples); limits refused in plain words; restart restores the settings; 1260 sample rows with strictly increasing `TimestampUtc` and 23 alarm rows with start and end times in SQL Server; and a silent simulator (status stays Connected, numbers dim and say stale after 3 s, notice after 5 skipped readings, readings resume by themselves when the simulator reconnects, nothing stored meanwhile). **Findings:** (1) the simulator's running pressure wave overrides a manual pressure in Simulation mode (simulator behaviour, see specs.md; since 03-Dec-2026 the backend holds the manual values until Runtime mode, so the live view and the alarms no longer depend on it); (2) FR-LOG-03 was not met: the serial traffic was only logged at Debug and a threshold change was not logged at all; fixed (non-poll commands and settings changes are logged at Information, `Logging:MinimumLevel` switches Debug on; 3 new MSTest tests, 384 in total). **Not proven:** the serial settings (9600 8N1 assumed, HHD ignores the baud rate) and a pulled USB cable (only the silent simulator was tried). Details: specs.md, "Phase 5 findings".

### Phase 6 - Archive, polish and hardening
- Archived-data viewer with date and time range and graph, with green and red colouring chosen by the user (current thresholds or thresholds active when stored) and zoom that re-queries finer detail.
- Reconnect and error handling, database-down behaviour.
- UX pass: colours, tooltips, spelling and grammar check, fast start, clean close.
- **Exit check:** acceptance criteria 1 to 9 in requirements-full.md section 11 pass. Tag `phase-6`.
- **Status (03-Dec-2026): in progress.** Done: the Archive tab (see specs.md, "Frontend"; `features/archive/` with one zoom per graph, the Limits card for the current limits, the Undo button removed from the Limits card, `core/archive-points.ts`, `core/archive-range.ts`, with Vitest specs; 24 new frontend tests, 102 in total; the backend archive endpoint existed since Phase 3); the shutdown path was checked in the code (the acquisition service closes the port on stop and the logger is disposed). Still to do with the user at the screen: database-down and cable-pull checks, the UX pass (tooltips, colours, spelling) and the exit check of criteria 1 to 9; then tag `phase-6` after the user agrees. UI round of 03-Dec-2026 (after the review at the screen): limit lines without text; alarms as a pop-up box at the top right with an OK button (the page no longer moves); current values without the words in range and out of range; Simulation button "Set" that shows the Live tab, the card fills the window; Settings shows the current port settings read only, without the Status block, the Settings heading and the dots after Reset to defaults; no help paragraph on the Live tab; Port Settings hidden while connected; Runtime is the mode after every connect (backend sends `set runtimeMode` when the device is in Simulation; second UI round of 03-Dec-2026: Reset to defaults keeps the port settings; the status chip is at the right end of the top bar and the alarm pop-up sits directly under it; the live window options are 30 minutes, 1 hour and 3 hours; the Archive opens on the last hour (there is no Last hour button; the quick buttons are 6 and 24 hours), refuses a start before 1 December 2026 on the screen and in the backend, and shows From, To and Show in three rows; the Alarms card shows only the history; fourth UI round of 03-Dec-2026: each live graph card has its own "Show the last" dropdown before its + button (the two windows are saved separately: `display.temperatureWindowMinutes` and `display.pressureWindowMinutes`; an old `settings.json` with `graphWindowMinutes` still loads, both windows then start at 1 hour); the Simulation tab is gone and its input card sits above the Current values card in the Live tab while the device is in Simulation mode; the Port Settings button stays but is disabled while connected (tooltip "Go to settings to see the port settings"); the mode switch is at the right end of the top bar, just before the status chip; the Archive shows no reading-count or limits note under the graph titles, and with "the limits at the time of storing" the two dashed limit lines follow the stored limits (steps where they changed) ; the Archive end (To) cannot be later than the current moment (on the screen and in the backend) ; alarms left open by a backend restart are ended at start-up. Review follow-up of 03-Dec-2026: the Live and Archive tabs, the green and red colours, the alarm pop-up with OK and the stored or current limits choice were checked in headless Chrome against the Mock device (screenshots, not kept); the migrations were applied and the samples and alarms saved on SQL Server Express (4 integration tests in `SqlServerIntegrationTests`, each run on its own temporary database, inconclusive when no server answers); `monitor-chart.component.spec.ts` checks the series, colours and limit lines with a fake chart; Reset to defaults keeps the stored mode (400 backend and 119 frontend tests).

### Phase 7 - Tests, remaining documents and release
- Complete MSTest unit tests (alarm engine, settings, protocol parser, API).
- Code review with Claude on the full code base and fix findings.
- Interface Document, Milestone Plan (from this file), Release Note, updates to the Requirements Document and to the Tismo Design Document (`software-design-document.docx`, draft 0.1 already exists). Move the Requirements Document to its Tismo template when shared.
- Tag the release, rehearse the demo for 08-Dec.
- **Exit check:** all tests pass, documents delivered, release tagged. Tag `release-1.0`.

## Dependencies and risks

| Risk | Impact | Mitigation |
|---|---|---|
| ~~Simulator or its protocol arrives late~~ | Closed 02-Dec: the simulator and the CLI document have arrived | Phases 2 to 4 and 6 still run on `MockDevice`; Phase 5 needs the HHD COM pair. |
| Simulator behaviour differs from the CLI document (serial settings, line ends, replies) | Rework in the adapter and parser | Keep the parser behind an interface and covered by unit tests; test against the simulator early once the COM pair exists. |
| Calibration removed from scope (02-Dec) | Smaller scope, one requirement fewer to demo | Requirements, specs, design and phases updated; revisit only if the team asks. |
| SQL Server details unknown | Phase 2 slips | **Closed 02-Dec:** local SQL Server 2025 Express (`.\SQLEXPRESS`), database `Monitor`, `dbcreator` granted and checked. |
| Developer account is not a local administrator | Driver installs and SQL role changes wait for the `admin` account | Batch such requests. Phases 2 to 4 need no admin rights. |
| Virtual COM pair not yet created (com0com failed with Code 52; HHD installed) | Real `SerialPortDevice` cannot be tested early | Optional. Use `MockDevice`; create the HHD pair when it is needed (decided 02-Dec). |
| Tismo templates arrive late (deferred by the team on 02-Dec; Word is not needed until Phase 7) | Documents need reformatting | Keep documents in Markdown so they are easy to move. |
| Short deadline | Scope too big | Use the *Must* and *Should* priorities in specs.md (M and S). Drop *Should* items first. |
