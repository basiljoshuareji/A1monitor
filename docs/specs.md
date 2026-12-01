# Specs - Team A1 Temperature and Pressure Monitor (PC software)

Draft v0.1, 01-Dec-2026. Source: the project PDF. Detail: `requirements-full.md`. Plan: `phases.md`. Design: `design.md`.
**M** = must, **S** = should. Numbers in brackets are PDF items (1.a to 1.q, FW = firmware section).

## Purpose and architecture
PC software to connect to a monitoring device (BMP280 pressure, PT1000 temperature) over USB-UART, configure it, show live and archived data, raise alarms and store everything. The firmware is out of scope; a simulator stands in for it.
- **Backend:** ASP.NET Core. Owns serial port, acquisition, alarms, SQL Server, settings JSON, Serilog.
- **Frontend:** Angular. Receives live data from the backend over SignalR.
- **Device access:** behind `ISerialDevice`. A built-in `MockDevice` is used until the simulator arrives.
- **Config source:** the device wins. On connect the app reads the device config, shows it and saves it to the JSON file.
- **Run mode:** one process. The backend also serves the built Angular app.

## Requirements

**Connection**
- M Set COM port, baud, data bits, parity, stop bits; list and refresh ports [1.a]
- M Connect / disconnect with a visible status; handle a lost port without crashing [1.b]

**Modes**
- M Set mode Runtime or Simulation and show the device's real mode [1.f]
- M Calibration mode is entered and left through the calibration feature [FW]

**Acquisition**
- M Temperature (°C) and pressure (hPa) acquired continuously; default every 1 s [1.g]
- M Show pressure as 4-20 mA (default 300 hPa = 4 mA, 1100 hPa = 20 mA, linear; provisional until the firmware range is known) [FW]
- M User can set the acquisition rate, 1 to 5 s [1.j]
- M Reject bad data lines, log them, keep running

**Thresholds**
- M Low and high limit for temperature [1.c] and for pressure [1.h]
- M Validate input (numeric, low < high); apply to device and read back what the device holds [1.n]

**Alarms**
- M Alarm when a value is outside its range, with clear text and cause; clears when back in range [1.d]
- M Alarm history stored (time, quantity, value, limit) [1.o]
- M A buzzer icon appears on screen while a value is outside its range; no audible sound [1.d]
- S Acknowledge an alarm

**Graphs**
- M Live temperature graph (X time, Y °C) and live pressure graph (X time, Y hPa) [1.e, 1.h, 1.l]
- M Green inside the thresholds, red outside; show threshold lines [1.m]
- M View archived data for a chosen date and time range as a graph [1.k]
- M Archive colouring: the user chooses the current thresholds or the thresholds that were active when each sample was stored [1.k, 1.m]
- M Live window chosen from a dropdown: 1 h (default), 6 h, 12 h
- M Zoom in and out on graphs; zooming in shows finer time detail
- S Hover shows exact value and time

**Simulation input**
- M In Simulation mode, send manual temperature and pressure to the firmware, validated [1.i]

**Calibration**
- M Start and stop calibration from the software (CLI commands) [FW]
- M Guided 2-point temperature calibration (low point, high point); values stored in device EEPROM and read back [FW]

**Configuration**
- M Built-in defaults; reset to defaults with a confirmation [1.n]
- M Write configuration to the device and read it back [1.n]
- M Save settings to a JSON file and load them automatically on start [1.p, 2.b]
- M Missing or corrupt settings file: start with defaults, warn the user

**Storage and logging**
- M Save every sample in MS SQL Server [1.o]; also alarms and calibrations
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
| Live graph window | 1 h (options 1 h, 6 h, 12 h) |
| Temperature low / high | 15 °C (from PDF) / 50 °C (to confirm) |
| Pressure low / high | 300 hPa / 1100 hPa (BMP280 range; provisional) |
| 4-20 mA scale | 300 hPa = 4 mA, 1100 hPa = 20 mA (provisional) |
| Mode | Runtime |
| Baud rate | 115200 (placeholder) |

## Serial protocol (PLACEHOLDER until the simulator arrives)
ASCII lines, CR LF. To device: `MODE RUN|SIM|CAL`, `SET TEMP_LOW|TEMP_HIGH|PRES_LOW|PRES_HIGH <v>`, `SET RATE <ms>`, `GET CFG`, `SIM <t> <p>`, `CAL START|POINT <n> <ref>|STOP`. From device: `DATA,<t>,<p>,<mA>`, `CFG,...`, `ACK`, `ERR,<text>`. Only the protocol adapter changes when the real one arrives.

## Open questions
1. SQL Server instance, authentication, database name. 2. .NET and Angular versions. 3. Defaults above. 4. Hysteresis near limits (proposed: none)? 5. Tismo templates and Redmine project. 6. GitLab URL. 7. Confirm the pressure range and 4-20 mA mapping with the firmware or simulator (the PDF's 400-900 hPa is only an example). 8. Pressure graph added because 1.g/1.h need it, though the PDF names only temperature on the Y axis.
