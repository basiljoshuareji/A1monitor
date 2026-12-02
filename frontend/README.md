# Pressure and Temperature Monitor - web interface

The Angular 22 user interface of the temperature and pressure monitor. It talks to the ASP.NET Core backend in `../backend` over REST and SignalR; it never touches the serial port.

## Run

1. Start the backend (see the main README). It listens on `http://localhost:5034`.
2. In this folder: `npm install` (once), then `npm start`.
3. Open `http://localhost:4200`. The dev server forwards `/api` and `/hubs` to the backend (`proxy.conf.json`).

## Commands

| Command | What it does |
|---|---|
| `npm start` | Development server with live reload |
| `npm test` | Unit tests (Vitest) |
| `npm run build` | Production build into `dist/` |

## Layout

- `src/app/core` - pure logic (buffer, down-sampling, zoom, validation, alarm texts) and the two services (`ApiService`, `LiveDataService`).
- `src/app/features` - one folder per screen part. The live graphs are a container (`live-graphs`) with shared controls (`graph-controls`) and two cards, `temperature-time-graph` and `pressure-time-graph`, built on one base class (`time-graph-base`) and one template (`time-graph-card.html`).
- `src/app/shared` - small shared pieces.

Every source file starts with a class header and every function has a function header, in the style of Appendix 1 of the requirements. Green and red are used only for "in range" and "out of range". See `../docs/specs.md` and `../docs/design.md` for the details.
