# Phase Plan - Team A1 Temperature and Pressure Monitor (Software)

**Deadline:** project review before the board on **Tue 08-Dec-2026**
**Target finish:** **Sat 05-Dec-2026**. Mon 07-Dec-2026 is buffer, polish and rehearsal only.
**Working days:** Tue 01, Wed 02, Thu 03, Fri 04, Sat 05, Mon 07 December 2026.

## Ground rules

1. **The day is a target, not a gate.** When a phase finishes early we start the next one at once. Time saved is kept for code review and for learning the code.
2. **Every phase ends with a push to GitLab** (commit on the main branch and a tag, for example `phase-1`).
3. **Simulator risk.** The simulator and its protocol have no delivery date yet. The real serial protocol lives in a single adapter (`ISerialDevice`). `MockDevice` is used first, and `SimulatorDevice` replaces it later. Only **Phase 5** needs the simulator.
4. Every C# file uses the class and function header templates from the PDF (Appendix 1). Serilog is the only logging framework.
5. Unit tests (MSTest) are written together with the code from Phase 2 onward, and completed in Phase 7.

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
- `git init`, add the GitLab remote, first push. **Needs the GitLab URL from the team.**
- **Exit check:** documents reviewed by the team, repository pushed and tagged `phase-1`.

### Phase 2 - Backend foundation
- .NET solution with projects for Core (domain and logic), Infrastructure (serial, database, settings) and Api, plus a test project.
- Serilog with a rolling file sink (console sink in development only).
- JSON settings service with defaults, validation, load, save and reset.
- MS SQL Server schema with EF Core migrations for Sample, Alarm and Calibration.
- `ISerialDevice` interface and `MockDevice` (generates temperature and pressure, answers the placeholder commands).
- Placeholder protocol parser and formatter.
- Unit tests: settings, protocol parser, 4-20 mA conversion.
- **Exit check:** solution builds, tests pass, database created by migration, mock produces samples. Tag `phase-2`.

### Phase 3 - Backend services and API
- Serial port discovery, connect and disconnect (real `SerialPort` adapter shell plus mock).
- Mode switch (Runtime, Simulation) and device configuration write and read-back.
- Acquisition loop with configurable rate (1 to 5 s, validated).
- Threshold and alarm engine (start, end, history).
- Sample, alarm and calibration persistence (each sample stores the limits active at that time); archive query with down-sampling and a threshold mode (stored or current limits).
- REST API and SignalR hub (`sample`, `alarm`, `connectionState`, `modeChanged`, `configChanged`).
- Unit tests: alarm engine, rate handling, API contracts.
- **Exit check:** an API client (for example Swagger and a small SignalR test page) shows live mock data, alarms and stored samples. Tag `phase-3`.

### Phase 4 - Angular UI core
- Application shell, theme, layout (connection and mode on top, graphs centre, thresholds and alarms beside).
- Connection panel (ports, parameters, connect and disconnect, status).
- Live temperature and pressure graphs: time on X, green inside and red outside thresholds, threshold lines, window dropdown (1 h, 6 h, 12 h) and zoom in and out.
- Threshold, rate and mode panels with validation and friendly tooltips.
- Alarm banner, buzzer icon (no sound) and alarm history.
- Settings auto-restore and reset to defaults.
- **Exit check:** full live demo against the backend with `MockDevice`. Tag `phase-4`.

### Phase 5 - Simulator integration (GATE)
**This is the first phase that cannot be finished or verified without the simulator and its protocol, baud rate and CLI specification.**
- `SimulatorDevice` replaces the placeholder protocol (adapter only).
- Verify connect, runtime data, threshold write and read-back, EEPROM-backed configuration after power cycle.
- Simulation mode: manual temperature and pressure input.
- Calibration mode: start, two-point guided calibration, stop, read-back of stored values.
- If the simulator is late: build Simulation and Calibration screens and backend flows against the mock with the placeholder protocol, then finish the verification when the simulator arrives.
- **Exit check:** all device-dependent acceptance criteria pass against the simulator. Tag `phase-5`.

### Phase 6 - Archive, polish and hardening
- Archived-data viewer with date and time range and graph, with green and red colouring chosen by the user (current thresholds or thresholds active when stored) and zoom that re-queries finer detail.
- Reconnect and error handling, database-down behaviour.
- UX pass: colours, tooltips, spelling and grammar check, fast start, clean close.
- **Exit check:** acceptance criteria 1 to 9 in requirements-full.md section 11 pass. Tag `phase-6`.

### Phase 7 - Tests, remaining documents and release
- Complete MSTest unit tests (alarm engine, 4-20 mA mapping, settings, protocol parser, API).
- Code review with Claude on the full code base and fix findings.
- Interface Document, Milestone Plan (from this file), Release Note, updates to the Requirements and Design documents. Move to the Tismo templates when shared.
- Tag the release, rehearse the demo for 08-Dec.
- **Exit check:** all tests pass, documents delivered, release tagged. Tag `release-1.0`.

## Dependencies and risks

| Risk | Impact | Mitigation |
|---|---|---|
| Simulator or its protocol arrives late | Phase 5 slips | Phases 1 to 4 and 6 run on `MockDevice`. Protocol isolated in one adapter. |
| Real protocol differs a lot from the placeholder | Rework in the adapter and parser | Keep the parser behind an interface and covered by unit tests. |
| SQL Server details unknown | Phase 2 slips | Ask early (Q5). Use LocalDB or a local instance during development. |
| Tismo templates arrive late | Documents need reformatting | Keep documents in Markdown so they are easy to move. |
| Short deadline | Scope too big | Use the *Must* and *Should* priorities in specs.md (M and S). Drop *Should* items first. |
