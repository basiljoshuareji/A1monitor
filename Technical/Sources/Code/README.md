# Head Start Project - Team A1

Temperature and pressure monitoring system: **PC software** (backend, frontend and database).
Firmware is represented by a simulator.

## Documents

| File | Content |
|---|---|
| [docs/specs.md](docs/specs.md) | Compact summary of the requirements (read this first) |
| [docs/requirements-full.md](docs/requirements-full.md) | Requirements Document: the single source of truth for requirements |
| [docs/requirements-document.docx](docs/requirements-document.docx) | Requirements Document on the Tismo template (Word), built from `specs.md` |
| [docs/phases.md](docs/phases.md) | Phase plan and schedule |
| [docs/design.md](docs/design.md) | Software design (draft) |

## Layout

This folder is `Technical/Sources/Code` of the company folder structure.

```
docs/        documents
backend/     ASP.NET Core solution (Core, Infrastructure, Api, Tests)
frontend/    Angular application
simulator/   simulator notes and scripts
```

## Status

Phases 1 to 5 are committed and tagged (`phase-1` to `phase-5`). Phase 5 (verification against the real simulator) is done: 384 backend tests and 72 frontend tests pass. See [docs/phases.md](docs/phases.md).

To try it: start the backend with `dotnet run --project backend/src/A1.Monitor.Api` (Development environment, connection string in user secrets), then in `frontend/` run `npm ci` (or `npm install`) and `npm start` (if `ng serve` shows errors inside `node_modules/rxjs`, delete `node_modules` and run `npm ci` again), and open `http://localhost:4200`. The backend uses the real serial port by default (start the simulator on COM14 and connect the app to COM15); set the environment variable `Device__Type=Mock` before starting it to use the built-in mock device with made-up data instead. A plain test page without Angular is at `http://localhost:5034/dev/live.html`.
