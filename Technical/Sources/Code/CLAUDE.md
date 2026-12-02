# CLAUDE.md - Head Start Project, Team A1

PC software for a temperature (PT1000) and pressure (BMP280) monitoring device. Firmware is out of scope; a simulator stands in for it. Deadline: project review Tue 08-Dec-2026, target finish Sat 05-Dec-2026.

## Read first
1. `docs/specs.md` - compact requirements (the working spec).
2. `docs/phases.md` - 7-phase plan, current status, simulator gate (Phase 5).
3. `docs/design.md` - design. `docs/requirements-full.md` is the **single source of truth for requirements** (requirement IDs, traceability, acceptance list); specs.md is its compact summary. Load it only when needed, and when it changes, update specs.md, design.md and phases.md to match.

## Stack and layout
ASP.NET Core backend (owns serial port, alarms, SQL Server via EF Core, settings JSON, Serilog) + Angular frontend (SignalR for live data). MS SQL Server. Monorepo: `docs/`, `backend/`, `frontend/`, `simulator/`, all inside `Technical/Sources/Code/` of the company folder structure (`Client Provided`, `Project Management`, `Quality Assurance`, `Technical`); open Claude Code in `Technical/Sources/Code`. Paths in this file are relative to `Technical/Sources/Code`. Backend projects: Core (pure logic), Infrastructure, Api, tests.

## Rules
- The serial protocol is the real firmware CLI (see `docs/specs.md`, "Serial protocol"): polled `get`/`set` commands, CR on send, replies end in CR CR LF, no pushed readings. Keep it behind `ISerialDevice` / `IDeviceProtocol`; `MockDevice` speaks the same CLI. Calibration is out of scope (removed 02-Dec-2026). Do not guess the serial settings (9600 8N1 is assumed, the user will confirm).
- Serilog is the only logging framework in C# projects.
- Every source file gets class and function header comments in the PDF's Appendix 1 style (`<summary>`, `<returns>`, `<param>`, `<Exceptions>`, `<remarks>`; class header framed by `////` lines).
- TypeScript files use the same header style (section 12 of `docs/requirements-full.md`), written as `///` comment lines: a framed class header, and `/// <summary>`, `<returns>`, `<param>`, `<Exceptions>` and `<remarks>` on every function (see `frontend/src/app/core/sample-buffer.ts`). Spec files get a class header and a one-line summary per test group.
- Unit tests use MSTest (backend) and Vitest (frontend). Keep logic free of I/O so it is testable.
- The device wins only for the mode (read with `get mode` on connect). Thresholds are backend-only (settings.json; the simulator cannot set or read them), and alarms are evaluated in the backend only, from the polled values. The acquisition loop is a single loop with no queue or buffer (try/catch around the database save).
- Green = in range, red = out of range on graphs; never use those colours for anything else.
- No spelling or grammar mistakes in UI text or documents.
- Phases move on as soon as one finishes. Each phase ends with a commit, a tag (`phase-N`) and a push to GitLab, after the user has agreed.

## Working agreements
- Ask the user when in doubt; do not guess open questions listed in `docs/specs.md`.
- Do not commit or push without being asked. Never commit secrets (connection strings, `appsettings.Development.json`).
- Keep `docs/` accurate: when a decision changes, update specs.md or design.md in the same step, because `docs/` is the memory between sessions.
- Time is logged in Redmine by the user. Claude is used for documentation and code review.

## Status
Phases 1 to 5 are committed and tagged (`phase-1` to `phase-5`). On 02-Dec-2026 the repository moved to `http://tismotrainees.tismotech.in/software_headstart_2026/project_basil.git` (now `origin`) and the code moved into `Technical/Sources/Code`; all later commits go to this repository. `main` there is protected (direct push is refused), so the work is pushed to the branch `basil-restructure` and merged into `main` by merge request; tags `phase-1` to `phase-5` are on the remote. Phase 5 (verification against the real simulator, with the user operating the simulator window) was done and checked on 02-Dec. Tests: 384 backend (MSTest) and 72 frontend (Vitest). Details: `docs/specs.md` ("Frontend", "Backend services and API", "Observed on the real simulator", "Development environment") and `docs/phases.md`. Decisions so far: .NET 10, Angular 22, ECharts 6, SQL Server Express `.\SQLEXPRESS` database `Monitor`; calibration removed; thresholds backend-only; the software's alarm is the single source of truth; the buzzer is the on-screen icon only; green and red only for in range and out of range. HHD COM pair exists (COM14 simulator, COM15 backend); the backend uses the real serial port by default (`Device:Type` = `SerialPort`); set `Device__Type=Mock` for made-up data. Phase 5 found: a running simulator pressure wave overrides a manual pressure in Simulation mode (stop the waves first); a silent simulator leaves the status "Connected" but the numbers go stale and a notice appears; logging is at Information (set `Logging__MinimumLevel=Debug` for the serial polls). Not proven: the serial settings (9600 8N1 assumed) and a pulled USB cable. Simulator files in `simulator/` are not committed. Last pushed commit `44b1636` (branch `basil-restructure`); the merge request into `main` is with the supervisor. Temporary duplicates of `docs/design.md` and `docs/requirements-full.md` sit in `Technical/Design` and `Technical/Requirements` (the user removes them later; keep them in step meanwhile). How to run, tests and the known `node_modules` problem (fix: `npm ci`): `docs/specs.md`, "Development environment". Simulator files stay untracked. Next: Phase 6 (Archive tab, polish); the open items are listed at the top of `docs/phases.md`.
