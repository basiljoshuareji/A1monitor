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

```
docs/        documents
backend/     ASP.NET Core solution (Core, Infrastructure, Api, Tests)
frontend/    Angular application
simulator/   simulator notes and scripts
```

## Status

Phases 1 and 2 are pushed (tags `phase-1` and `phase-2`). Phase 3 (backend services and API) is built and checked with the mock device: 380 unit tests pass, live data, alarms and archive work against SQL Server. The Angular UI (Phase 4) is next. See [docs/phases.md](docs/phases.md).

To try the backend: `dotnet run --project backend/src/A1.Monitor.Api` (Development environment, connection string in user secrets), then open `http://localhost:5034/dev/live.html`.
