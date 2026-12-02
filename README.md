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

Phase 1 (documents and repository) done locally. Phase 2 (backend foundation) is built: 181 unit tests pass and the `Monitor` database is created by migration. Nothing is pushed yet. See [docs/phases.md](docs/phases.md).
