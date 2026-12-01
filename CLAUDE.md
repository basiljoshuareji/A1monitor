# CLAUDE.md - Head Start Project, Team A1

PC software for a temperature (PT1000) and pressure (BMP280) monitoring device. Firmware is out of scope; a simulator stands in for it. Deadline: project review Tue 08-Dec-2026, target finish Sat 05-Dec-2026.

## Read first
1. `docs/specs.md` - compact requirements (the working spec).
2. `docs/phases.md` - 7-phase plan, current status, simulator gate (Phase 5).
3. `docs/design.md` - design. `docs/requirements-full.md` is the **single source of truth for requirements** (requirement IDs, traceability, acceptance list); specs.md is its compact summary. Load it only when needed, and when it changes, update specs.md, design.md and phases.md to match.

## Stack and layout
ASP.NET Core backend (owns serial port, alarms, SQL Server via EF Core, settings JSON, Serilog) + Angular frontend (SignalR for live data). MS SQL Server. Monorepo: `docs/`, `backend/`, `frontend/`, `simulator/`. Backend projects: Core (pure logic), Infrastructure, Api, tests.

## Rules
- The serial protocol is a **placeholder** until the simulator arrives. Keep it behind `ISerialDevice` / `IDeviceProtocol`; use `MockDevice` until then.
- Serilog is the only logging framework in C# projects.
- Every source file gets class and function header comments in the PDF's Appendix 1 style (`<summary>`, `<returns>`, `<param>`, `<Exceptions>`, `<remarks>`; class header framed by `////` lines).
- Unit tests use MSTest. Keep logic free of I/O so it is testable.
- Device config wins on connect. Alarms are evaluated in the backend only. The acquisition loop is a single loop with no queue or buffer (try/catch around the database save).
- Green = in range, red = out of range on graphs; never use those colours for anything else.
- No spelling or grammar mistakes in UI text or documents.
- Phases move on as soon as one finishes. Each phase ends with a commit, a tag (`phase-N`) and a push to GitLab, after the user has agreed.

## Working agreements
- Ask the user when in doubt; do not guess open questions listed in `docs/specs.md`.
- Do not commit or push without being asked. Never commit secrets (connection strings, `appsettings.Development.json`).
- Keep `docs/` accurate: when a decision changes, update specs.md or design.md in the same step, because `docs/` is the memory between sessions.
- Time is logged in Redmine by the user. Claude is used for documentation and code review.

## Status
Phase 1 (documents, repo skeleton) done locally; not yet in git. Waiting for: GitLab URL, SQL Server details, .NET and Angular versions, Tismo templates.
