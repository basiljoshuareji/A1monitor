# Requirements Document - full draft (single source of truth)

> This is the single source of truth for requirements. `specs.md` is its compact summary and must be updated whenever this file changes. This version is also the source for the Tismo Requirements Document.

**Project:** Head Start Project – Temperature and Pressure Monitoring System using LCD
**Team:** A1 (Tismo)
**Part covered:** PC software (firmware is out of scope; it is represented by a simulator)
**Document version:** 0.1 (draft for review)
**Date:** 01-Dec-2026
**Review deadline:** 08-Dec-2026 (project review before the board)
**Source:** "Head start project_A1_Requirements_Software.pdf" (referred to as *the PDF*)
**Status:** Draft. This file is the working requirements baseline. It will be moved onto the Tismo Requirements Document template when the template is shared.

> Items marked **TBD** or **(to confirm)** are open and are collected in section 13.

---

## 1. Purpose and scope

### 1.1 Purpose
This document defines what the PC software of the Temperature and Pressure Monitoring System must do. The software lets a user connect to the monitoring device over USB-UART, configure it, watch temperature and pressure live, receive alarms, store the readings and review archived data.

### 1.2 In scope
- Connection to the device (or simulator) over a USB-UART serial port.
- Setting the device mode (Runtime, Simulation).
- Configuring thresholds, the acquisition rate and reading the configuration back from the device.
- Live and archived graphs for temperature and pressure.
- Alarms when a value is outside its threshold range.
- Storage of readings in MS SQL Server, and of settings in a JSON file.
- Logging with Serilog.
- The documents listed in section 10.

### 1.3 Out of scope
- Firmware (BMP280 and PT1000 acquisition, 4-20 mA output, LED and buzzer control, EEPROM handling). The software only configures it and displays what it reports.
- Hardware design.
- Calibration (Calibration mode, the two-point calibration and its stored values). Removed from the software scope on 02-Dec-2026; it stays a firmware matter and the software sends no calibration commands.
- Any sensor other than BMP280 (pressure) and PT1000 (temperature).

---

## 2. System context

```
 +----------------------+   USB-UART   +---------------------------+   REST + SignalR   +------------------+
 | Device / Simulator   |<------------>| Backend (ASP.NET Core)    |<------------------>| Frontend         |
 | (firmware)           |   serial     |  - serial device adapter  |    (localhost)     | (Angular SPA)    |
 +----------------------+              |  - acquisition + alarms   |                    |  - graphs, forms |
                                       |  - settings (JSON file)   |                    +------------------+
                                       |  - Serilog logs           |
                                       +-------------+-------------+
                                                     | EF Core
                                                     v
                                              +--------------+
                                              | MS SQL Server|
                                              +--------------+
```

**Architecture decision (confirmed with the team):** an ASP.NET Core backend owns the serial port, database, settings file and logging. The Angular frontend is the user interface and receives live data from the backend over SignalR. The browser never talks to the serial port directly.

---

## 3. Definitions and abbreviations

| Term | Meaning |
|---|---|
| BMP280 | Barometric pressure sensor used by the firmware. |
| PT1000 | Platinum resistance temperature sensor used by the firmware. |
| hPa | Hectopascal, the pressure unit. |
| 4-20 mA | Industrial current-loop output that the firmware maps from pressure (default 300 hPa = 4 mA, 1100 hPa = 20 mA; the PDF's 400-900 hPa is an example; provisional). |
| Runtime mode | Firmware reads real sensor values and produces the outputs. |
| Simulation mode | Firmware takes temperature and pressure values from the CLI (sent by the software) instead of the sensors. |
| Calibration mode | Firmware mode for calibrating the temperature sensor. Out of scope for the software (02-Dec-2026). |
| EEPROM | Non-volatile memory in the device that stores thresholds (and the firmware's calibration values). |
| CLI | Command-line interface of the firmware, used over the serial port. |
| Threshold | A low and a high limit for a measured value. A value outside the range is an alarm condition. |
| Sample | One reading (temperature, pressure, timestamp) from the device. |

---

## 4. Assumptions and constraints

1. The device or simulator appears to the PC as a serial (COM) port.
2. The serial protocol is the firmware CLI received on 02-Dec-2026 (section 7.1; full text in specs.md, "Serial protocol"). Parts of it are still to be confirmed on the simulator (serial settings).
3. The device does not push readings. The software polls it once per acquisition interval (default 1 second) with `get temperature` and `get pressure`.
4. The firmware generates the LED, buzzer and 4-20 mA outputs. The software does not drive them.
5. The software runs on Windows 11 for the review. Microsoft SQL Server 2025 Express (instance `.\SQLEXPRESS`, Windows authentication, database `Monitor`) is available on the same machine.
6. The software is used by one operator at a time on a single PC.

---

## 5. Functional requirements

**Priority:** *Must* = needed for the review. *Should* = valuable, done if time allows.
**Source** points to the item in the PDF (for example 1.c = Software Requirements, Functional, item c). "FW" means the firmware section of the PDF.

### 5.1 Connection (FR-CONN)

| ID | Requirement | Priority | Source | Acceptance |
|---|---|---|---|---|
| FR-CONN-01 | The user can set the connection parameters: COM port, baud rate, data bits, parity and stop bits. | Must | 1.a | All five parameters are editable and used on connect. |
| FR-CONN-03 | The user can connect to and disconnect from the device with one action each. | Must | 1.b | Connect starts data flow. Disconnect stops it and releases the port. |
| FR-CONN-04 | The connection state (Disconnected, Connecting, Connected, Error) is always visible. | Must | 1.b | The status indicator changes with the real state. |
| FR-CONN-05 | If the port is lost or the connection fails, the software shows a clear message, stays responsive and allows reconnecting. | Must | 2.b | Unplugging the device shows an error and does not crash the app. |
| FR-CONN-06 | The last used connection parameters are remembered and pre-filled on the next start. | Should | 2.b | Restart shows the previous values. |

### 5.2 Operating modes (FR-MODE)

| ID | Requirement | Priority | Source | Acceptance |
|---|---|---|---|---|
| FR-MODE-01 | The user can set the device mode to Runtime or Simulation. | Must | 1.f, FW | The mode command is sent and the confirmed mode is shown. |
| FR-MODE-02 | The software shows the current mode reported by the device. After every connect the mode is Runtime: a device that is still in Simulation is switched to Runtime. | Must | 1.f | After a connect the device is in Runtime mode and the UI shows it, also when the device was left in Simulation mode. |
| FR-MODE-03 | Features that apply only to a mode are disabled in other modes (for example manual input only in Simulation mode). | Must | 2.b | Disabled controls show a tooltip that explains why. |
| FR-MODE-04 | ~~Calibration mode is entered and left through the calibration feature (section 5.8).~~ **Removed 02-Dec-2026** (calibration is out of scope). | Removed | FW | None. |

### 5.3 Data acquisition (FR-ACQ)

| ID | Requirement | Priority | Source | Acceptance |
|---|---|---|---|---|
| FR-ACQ-01 | The software acquires temperature and pressure values from the device continuously while connected. | Must | 1.g | Both values update on screen while connected. |
| FR-ACQ-02 | The latest temperature (°C) and pressure (mbar, the same value as hPa) are shown as numbers with units. | Must | 1.g | Values match the data sent by the device. The 4-20 mA (current loop) value is not shown and not calculated (removed 03-Dec-2026). |
| FR-ACQ-03 | The user can set the data acquisition rate. The default is 1 second. | Must | 1.j, FW | A changed rate takes effect without restarting the app. Allowed range is 1s to 5s. The rate is the backend polling interval (the CLI has no rate command). |
| FR-ACQ-04 | Every sample carries a timestamp assigned when it is received by the backend. | Must | 1.o | Stored samples have timestamps in order. |
| FR-ACQ-05 | Invalid or malformed data from the device is rejected, logged and does not stop acquisition. | Must | 2.b | A bad line is logged with a warning and the next good line is shown. |

### 5.4 Thresholds (FR-THR)

| ID | Requirement | Priority | Source | Acceptance |
|---|---|---|---|---|
| FR-THR-01 | The user can set a low and a high threshold for temperature. | Must | 1.c | Values are accepted, validated, saved in the settings and used by the backend to decide alarms. They are not sent to the device (see FR-THR-04). |
| FR-THR-02 | The user can set a low and a high threshold for pressure. | Must | 1.h | Same as FR-THR-01 for pressure. |
| FR-THR-03 | Input is validated: numeric, within the sensor range, and low is less than high. Invalid input is explained in friendly words. | Must | 2.b | Entering low above high shows a message and blocks Apply. |
| FR-THR-04 | Thresholds are **backend-only**: the backend keeps them (saved in settings.json) and checks every sample that arrives over the serial port against them. They are never written to the device. | Must | 1.n | After Apply, a value outside the new range raises an alarm on the next sample, and the screen shows the values the backend holds. **Decision 02-Dec-2026:** the simulator cannot set or read thresholds (`set temperatureThreshold` and `set pressureThreshold` answer `ACK 2`, and the get commands return the current value), so the original wording "apply to the device and read back" is dropped. |
| FR-THR-05 | The software provides initial default thresholds (section 8.3). | Must | 1.n | A first run shows the default values. |

### 5.5 Alarms (FR-ALM)

| ID | Requirement | Priority | Source | Acceptance |
|---|---|---|---|---|
| FR-ALM-01 | An alarm is raised when a temperature or pressure value is outside its threshold range. | Must | 1.d | A value below low or above high raises an alarm, and the alarm record says which one (FR-ALM-03). **Confirmed 02-Dec-2026:** both limits are set by the user; the value that is checked is the one received over the serial port. |
| FR-ALM-02 | An active alarm is shown with a clear visual indicator that states the cause (for example "Temperature below low limit: 12.4 °C < 15.0 °C"). | Must | 1.d | The pop-up appears at the top right, over the page, with the correct text and clears when the value returns in range. |
| FR-ALM-03 | Every alarm start and end is stored with timestamp, quantity, value, limit and type (low or high) in the alarms table of database | Must | 1.d, 1.o | The alarm history shows entries after a test run. |
| FR-ALM-04 | The user can press OK on an alarm pop-up. OK hides the pop-up but keeps the history. A new alarm shows again. | Should | 2.b | OK hides the pop-up for that event only. |
| FR-ALM-05 | A buzzer icon pops up in the screen to show value is outside threshold | Must | 1.d | No need to generate audible sound. **Confirmed 02-Dec-2026:** on-screen icon only; the software never sends `set buzzer` to the device. |

### 5.6 Graphs and display (FR-GRF)

| ID | Requirement | Priority | Source | Acceptance |
|---|---|---|---|---|
| FR-GRF-01 | Data is displayed in graphical form. | Must | 1.e | Live graphs are visible on the main screen. |
| FR-GRF-02 | The live temperature graph has time on the X axis and temperature on the Y axis. | Must | 1.l | Axes are labelled with units. |
| FR-GRF-03 | A separate live pressure graph (time on X, pressure in hPa on Y) is provided. | Must | 1.h | Pressure graph is visible and updates live. |
| FR-GRF-04 | Values within the thresholds are drawn in **green** and values outside the thresholds in **red**. Threshold lines are shown on the graph. | Must | 1.m | Forcing a value outside range turns the point or segment red. |
| FR-GRF-05 | The live graph shows a scrolling window (default last 1 hour). The user can change the window. | Must | 2.b | Window length can be changed using a drop down menu, "Show the last", in the header of each graph card, before the + button, with the options 30 min, 1 hr, 3 hr. The two graphs have their own windows, which are saved separately. |
| FR-GRF-06 | Graph can be Zoomed in and out. Zooming in should break down the time furthur down| Must | 2.b | Zoom out should do the reverse. The buttons, and the wheel with the cursor at the right edge of the graph, keep the graph live: only the visible span changes and the newest readings stay in view. The wheel elsewhere in the graph zooms around the time under the cursor and freezes the view. |
| FR-GRF-07 | Hovering a point shows its exact value and time. | Should | 2.b | Tooltip appears on hover. |

### 5.7 Simulation mode input (FR-SIM)

| ID | Requirement | Priority | Source | Acceptance |
|---|---|---|---|---|
| FR-SIM-01 | In Simulation mode the user can enter a temperature and a pressure value manually and set them on the firmware with the Set button. | Must | 1.i | The input card is part of the Live tab (there is no Simulation tab): it appears above the Current values card while the device is in Simulation mode and is removed in Runtime mode. The sent values appear in the live view and drive the alarms until the user switches back to Runtime mode. The archive keeps the values read from the device. |
| FR-SIM-02 | Manual inputs are validated against the sensor range. | Must | 2.b | Out-of-range entry is refused with a message. |

### 5.8 Calibration (FR-CAL) - REMOVED FROM SCOPE (02-Dec-2026)

Calibration stays a firmware matter. The software sends no calibration commands, shows no calibration screens and stores no calibration records. The IDs below are kept so that the traceability stays clear.

| ID | Requirement | Priority | Source | Acceptance |
|---|---|---|---|---|
| FR-CAL-01 | ~~Start and stop calibration mode from the software.~~ | Removed | FW | None. |
| FR-CAL-02 | ~~Guided 2-point temperature calibration.~~ | Removed | FW | None. |
| FR-CAL-03 | ~~Reference temperature entry and capture command per point.~~ | Removed | FW | None. |
| FR-CAL-04 | ~~Read and show the calibration values stored in the device.~~ | Removed | FW | None. |
| FR-CAL-05 | ~~Calibration results stored in the database.~~ | Removed | 1.o | None. |

### 5.9 Configuration persistence (FR-CFG)

| ID | Requirement | Priority | Source | Acceptance |
|---|---|---|---|---|
| FR-CFG-01 | The software has built-in default values for all settings. | Must | 1.n | A fresh install shows defaults. |
| FR-CFG-02 | The mode is written to the device and read back from the device. The other settings (thresholds, acquisition rate) are kept by the backend, because the device has no commands for them. | Must | 1.n, FW | After a mode change the screen shows the mode that the device reports (`get mode`); after a connect it is Runtime. |
| FR-CFG-03 | The user can reset all settings to defaults with a confirmation step. | Must | 1.n | Reset restores the defaults on screen and in settings.json for the limits, the reading rate and the two graph windows; the port settings and the stored mode are kept (the reset sends nothing to the device, so the stored mode must keep matching it). |
| FR-CFG-04 | Settings are saved to a file in **JSON** format. | Must | 1.p | The JSON file is created and is human readable. |
| FR-CFG-05 | On start-up the software loads the saved settings automatically (remembers the previous session). | Must | 2.b | Restart shows the same settings. |
| FR-CFG-06 | If the settings file is missing or corrupt, the software starts with defaults, logs a warning and tells the user. | Must | 2.b | Deleting or corrupting the file does not crash the app. |

### 5.10 Data storage and archive (FR-DAT)

| ID | Requirement | Priority | Source | Acceptance |
|---|---|---|---|---|
| FR-DAT-01 | Every acquired sample is saved in the MS SQL Server database. | Must | 1.o | Rows appear in the Samples table during acquisition. |
| FR-DAT-02 | Alarm events are saved in the database. | Must | 1.o | Rows appear in the Alarms table. |
| FR-DAT-03 | The user can select a date and time range and view the archived data as a graph (temperature and pressure). User can also select whether to use the current thresholds or thresholds that were active when the sample was stored| Must | 1.k | Selecting a range draws the stored data. The start cannot be before 1 December 2026 (local time); an earlier start is refused on the screen and by the backend. The end cannot be later than the current moment; a later end is replaced by the current time on the screen and is refused by the backend (one minute of clock tolerance). With the limits of the time of storing, the two dashed limit lines follow those limits (they step where the limits changed). |
| FR-DAT-04 | The archive graph also uses green and red colouring against the thresholds that were active when the sample was stored or the current ones This choice is taken from the user. | Must | 1.m | Out-of-range archived points are red. |
| FR-DAT-05 | If the database is not reachable, live monitoring continues and the user sees a warning; samples during the outage are not saved. | Should | 2.b | Stopping SQL Server does not stop the live graph. |
| FR-DAT-06 | Large archive queries are down-sampled for display so the graph stays responsive. | Should | 2.b | A day of 1 s data draws in under 3 seconds. |

### 5.11 Logging (FR-LOG)

| ID | Requirement | Priority | Source | Acceptance |
|---|---|---|---|---|
| FR-LOG-01 | All C# projects use **Serilog** for logging. | Must | 1.q | No other logging framework is used. |
| FR-LOG-02 | Logs are written to a rolling file | Must | 1.q | Log files appear and roll daily. |
| FR-LOG-03 | Serial traffic (commands sent and responses received) and errors are logged. Sensitive data is never logged. | Must | 1.q | A connect and a threshold change are visible in the log. |

---

## 6. Non-functional requirements

### 6.1 Usability (NFR-USE)

| ID | Requirement | Source |
|---|---|---|
| NFR-USE-01 | The application remembers settings from the previous session and loads them automatically. | 2.b |
| NFR-USE-02 | A pleasant, consistent colour scheme is used. Green and red are reserved for in-range and out-of-range meaning. Colours also pass a contrast check so the text is readable. | 2.b |
| NFR-USE-03 | The UI elements are placed for easy and efficient use: connection and mode at the top, live graphs in the centre, thresholds and alarms beside them. | 2.b |
| NFR-USE-04 | Help messages and tooltips are informative and friendly. | 2.b |
| NFR-USE-05 | The application starts fast (target: UI visible within 3 seconds of launch) and closes cleanly when told to (serial port released, logs flushed). | 2.b |
| NFR-USE-06 | All text on screen and in documents is free of spelling and grammar mistakes. | 2.b |


### 6.2 Reliability (NFR-REL)

| ID | Requirement |
|---|---|
| NFR-REL-01 | No unhandled exception ends the application. Errors are logged and reported to the user in plain words. |
| NFR-REL-02 | Serial and database failures are isolated from each other and from the UI. |
| NFR-REL-03 | All user input is validated on the frontend and again on the backend. |

### 6.3 Maintainability (NFR-MNT)

| ID | Requirement | Source |
|---|---|---|
| NFR-MNT-01 | Every source file is well commented. C# classes and methods use the **Class Header** and **Function Header** templates from Appendix 1 of the PDF (reproduced in section 12). | 2.a |
| NFR-MNT-02 | The serial protocol is isolated in one adapter behind an interface so that the mock device and the real simulator are interchangeable. | Design |
| NFR-MNT-03 | Business logic (alarm evaluation, protocol parsing, settings validation) is separated from I/O so that it can be unit tested. | 3.f |

### 6.4 Security (NFR-SEC)

| ID | Requirement |
|---|---|
| NFR-SEC-01 | The backend listens on localhost only by default. |
| NFR-SEC-02 | Database credentials are not stored in source control. |
| NFR-SEC-03 | Inputs sent to the device are validated to prevent malformed commands (no injection of extra CLI commands through text fields). |

### 6.5 Portability (NFR-PRT)

| ID | Requirement |
|---|---|
| NFR-PRT-01 | The software runs on Windows 11 and is started with a documented, simple procedure. |

---

## 7. Interface requirements (summary)

The detailed definitions go into the Interface Document (later phase). This section fixes the shape.

### 7.1 Device serial interface (the firmware CLI, received 02-Dec-2026)

The full command list is in `specs.md`, "Serial protocol". The source is `Head start project_A1_CLI Document.xlsx - Sheet1.pdf`. Summary:

- Transport: serial, 9600 baud, 8 data bits, no parity, 1 stop bit (8N1) assumed from the simulator default. **To be confirmed.** Parameters are user-configurable (FR-CONN-01).
- Format: ASCII, one message per line. The document says CR; the simulator accepts commands ended with CR and ends its replies with CR CR LF. The reader splits on CR and LF and skips empty lines.
- Software to device: `set` commands (reply `ACK <code>`: 0 ok, 1 invalid argument, 2 invalid command, 3 cannot be processed in the current mode) and `get` commands (reply `RSP ...`). The software uses: `set runtimeMode`, `set simulationMode`, `set temperature|pressure <v>` (Simulation mode), `set temperatureUnit`, `set pressureUnit mbar`, `set buzzer on|off`, `get mode`, `get temperature`, `get pressure`, `get alarmStatus`. The threshold commands are **not used** (thresholds are backend-only, FR-THR-04).
- Observed on the real simulator (02-Dec-2026, details in specs.md): replies end in CR CR LF; the mode words are `RUNTIME` and `SIMULATION`; the default pressure unit is shown as `hPa`; an unknown get gives `RSP ERROR`; no NOTIFY line was seen.
- Device to software without a request: `NOTIFY PRS|TMP|SYS_ERROR <0|1>`.
- The calibration commands in the CLI are not used (calibration is out of scope).

### 7.2 Backend to frontend

- **REST (JSON):** connection, mode, settings, thresholds, archive query, alarm history.
- **SignalR hub:** live events: `sample`, `alarm`, `connectionState`, `modeChanged`, `configChanged`.

### 7.3 Backend to database

- Entity Framework Core with MS SQL Server. Tables: Samples and Alarms (section 8.1).

---

## 8. Data requirements

### 8.1 Stored entities

| Entity | Main fields |
|---|---|
| Sample | Id, Timestamp (UTC), Temperature (°C), Pressure (hPa), Mode, TemperatureInRange, PressureInRange |
| Alarm | Id, StartTime, EndTime (null while active), Quantity (Temperature or Pressure), Type (Low or High), Value, Limit, Acknowledged |
### 8.2 Settings file (JSON)

Example, with field names as proposed (final names in the design document):

```json
{
  "connection": { "portName": "COM3", "baudRate": 9600, "dataBits": 8, "parity": "None", "stopBits": "One" },
  "mode": "Runtime",
  "acquisitionRateSeconds": 1,
  "temperature": { "low": 15.0, "high": 50.0 },
  "pressure": { "low": 300.0, "high": 1100.0 },
  "display": { "temperatureWindowMinutes": 60, "pressureWindowMinutes": 60 }
}
```

### 8.3 Default values (to confirm)

| Setting | Default | Note |
|---|---|---|
| Acquisition rate | 1 s | From the PDF (periodic interval of 1 sec). |
| Temperature low | 15 °C | From the PDF example. |
| Temperature high | 50 °C | **To confirm.** Not given in the PDF. |
| Pressure low | 300 hPa | BMP280 measuring range. **Provisional, confirm with firmware.** |
| Pressure high | 1100 hPa | BMP280 measuring range. **Provisional, confirm with firmware.** |
| Mode | Runtime | |
| Baud rate | 9600 | The simulator default. **To confirm** (serial settings). |

---

## 9. Technology and tooling constraints

| ID | Constraint | Source |
|---|---|---|
| CON-01 | Visual Studio Code is the development environment. | 4.a |
| CON-02 | C#, .NET (ASP.NET Core), Angular and MS SQL Server are the technologies. | 4.b |
| CON-03 | Claude is used for documentation and code review. | 4.c |
| CON-04 | Git is the repository, hosted on GitLab. Progress is pushed after each phase. | 4.d |
| CON-05 | Time is logged in Redmine. | 4.e |
| CON-06 | MSTest is used for unit testing. | 4.f |
| CON-07 | Serilog is used for logging in all C# projects. | 1.q |

---

## 10. Documentation deliverables

| Document | Planned phase | Status |
|---|---|---|
| Requirements document (this file, moved to the Tismo template) | Phase 1 | Draft v0.1 |
| Design document | Phase 1 | Draft (see design.md) |
| Interface document | Phase 7 | Not started |
| Milestone plan | Phase 7 (outline in phases.md) | Outline only |
| Unit tests (MSTest) | Phase 7 (alongside code from Phase 2) | Not started |
| Code review (using Claude) | Phase 7, and after each phase | Not started |
| Release note | Phase 7 | Not started |

The Tismo templates will be shared later. Until then, Markdown drafts are used.

---

## 11. Acceptance criteria (summary)

The project is accepted at the review when, using the simulator or the mock device:

1. The user connects and disconnects with chosen parameters, and the status is correct.
2. Temperature and pressure appear live as numbers and graphs.
3. Values inside the thresholds are green and outside are red, and an alarm pop-up and a buzzer icon show and clear correctly.
4. Thresholds and rate can be changed and take effect in the backend (an out-of-range value raises an alarm); the mode can be changed and is read back from the device.
5. Simulation mode accepts manual values and these drive the display and alarms.
6. ~~Calibration~~ (removed from scope 02-Dec-2026; this item is intentionally empty so the numbering stays stable).
7. Restarting the application restores the previous settings. Reset to defaults works.
8. Samples and alarms are in the SQL Server database, and a past range can be viewed as a graph.
9. Serilog logs exist for the session.
10. Source files carry the header comments, and MSTest unit tests pass.

---

## 12. Appendix: header comment templates (from the PDF)

**Class header**

```csharp
//////////////////////////////////////////////////////////////////////////
/// <summary>
/// summary details ....
/// </summary>
/// <remarks>
/// Longer comments can be associated with a type or member
/// through the remarks tag.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
```

**Function header**

```csharp
/// <summary>
/// Some other method.
/// </summary>
/// <returns>
/// Return results are described through the returns tag.
/// </returns>
/// <param name="a">Parameter description goes here.</param>
/// <param name="b">Parameter description goes here.</param>
///<Exceptions>
/// Exception details
///</Exceptions>
/// <remarks>
/// Longer comments can be associated with a type or member
/// through the remarks tag.
/// </remarks>
```

---

## 13. Open questions and assumptions to confirm

| # | Question or assumption | Needed by |
|---|---|---|
| Q1 | Serial protocol and CLI commands. **Resolved (02-Dec-2026):** the CLI document arrived (section 7.1). Still open: baud rate and the other serial settings (9600 8N1 assumed), to be confirmed on the simulator. | Phase 5 |
| Q2 | Allowed range of the acquisition rate. **Resolved:** 1 s to 5 s (FR-ACQ-03). | Closed |
| Q3 | Default values for temperature high, pressure low and pressure high (section 8.3). | Phase 3 |
| Q4 | Is a browser beep on alarm needed? **Resolved:** no sound; a buzzer icon is shown (FR-ALM-05). | Closed |
| Q5 | MS SQL Server instance name, authentication and database name. **Resolved (02-Dec-2026):** SQL Server 2025 Express, instance `.\SQLEXPRESS`, Windows authentication, database `Monitor`. | Closed |
| Q6 | Angular and .NET versions to use. **Resolved (02-Dec-2026):** .NET 10 (LTS) and Angular 22. | Closed |
| Q7 | Tismo document templates and the Redmine project/issue to log time against. **Deferred (02-Dec-2026):** not needed now. | Phase 7 |
| Q8 | GitLab repository URL and branch strategy. **Resolved (02-Dec-2026):** first the existing `origin` remote (`.../basiljoshua/trainingproj.git`), since 02-Dec-2026 the new repository `http://tismotrainees.tismotech.in/software_headstart_2026/project_basil.git` (now `origin`); commits go on a working branch (`main` is protected on the new repository; merge request into `main`) with a tag per phase. The code lives in `Technical/Sources/Code` of the company folder structure. | Closed |
| Q9 | Should the alarm use hysteresis (a small margin) to avoid flicker near a limit? The PDF does not say. Proposed: no hysteresis in the first version. | Phase 3 |
| Q10 | Archive colouring uses thresholds at the time of storing or the current ones. **Resolved:** the user chooses (FR-DAT-03, FR-DAT-04). | Closed |
| Q11 | The PDF says the graph Y axis is "Temperature", but items 1.g and 1.h need pressure too. This spec adds a pressure graph. | Resolved here, confirm |
| Q12 | The PDF date "01-Dec-26" is read as 1 December 2026. | Confirm |
| Q13 | Calibration in the software. **Resolved (02-Dec-2026):** removed from scope (section 5.8). It remains a firmware matter. | Closed |
| Q14 | The device cannot set or read thresholds. **Resolved (02-Dec-2026):** thresholds are backend-only (FR-THR-04). Still to ask the simulator owner, not blocking: whether the firmware has working threshold commands and sends NOTIFY lines. | Closed |

---

## 14. Traceability matrix (PDF to this specification)

| PDF item | Text (short) | Covered by |
|---|---|---|
| 1.a | Set USB UART connection parameters | FR-CONN-01 |
| 1.b | Connect / disconnect | FR-CONN-03, FR-CONN-04 |
| 1.c | Specify threshold limit (low, high) | FR-THR-01, FR-THR-03, FR-THR-04 |
| 1.d | Alarm when outside range | FR-ALM-01 to FR-ALM-05 |
| 1.e | Display data graphically | FR-GRF-01 |
| 1.f | Set mode (Runtime, Simulation) | FR-MODE-01, FR-MODE-02 |
| 1.g | Temperature and pressure acquisition and display | FR-ACQ-01, FR-ACQ-02, FR-GRF-02, FR-GRF-03 |
| 1.h | Pressure threshold and pressure graph | FR-THR-02, FR-GRF-03 |
| 1.i | Simulation mode manual input | FR-SIM-01, FR-SIM-02 |
| 1.j | Set data acquisition rate | FR-ACQ-03 |
| 1.k | View archived data as graph | FR-DAT-03, FR-DAT-04, FR-DAT-06 |
| 1.l | Current values graph, X time, Y temperature | FR-GRF-02 |
| 1.m | Green within, red outside threshold | FR-GRF-04, FR-DAT-04 |
| 1.n | Config saved and retrieved (mode from the device; thresholds and rate in the backend), defaults, reset | FR-CFG-01 to FR-CFG-03, FR-THR-04, FR-THR-05 |
| 1.o | Acquired data saved in database | FR-DAT-01, FR-DAT-02, FR-ACQ-04 |
| 1.p | Settings saved in JSON file | FR-CFG-04, FR-CFG-05 |
| 1.q | Serilog logging | FR-LOG-01 to FR-LOG-03, CON-07 |
| 2.a | Well commented source, header templates | NFR-MNT-01 |
| 2.b | Live window choice and zoom | FR-GRF-05, FR-GRF-06 |
| 2.b | Remember settings | FR-CFG-05, NFR-USE-01 |
| 2.b | Pleasant colour scheme | NFR-USE-02 |
| 2.b | UI elements placed for easy use | NFR-USE-03 |
| 2.b | Informative, friendly tooltips | NFR-USE-04 |
| 2.b | Fast start, closes when told | NFR-USE-05 |
| 2.b | No spelling or grammar mistakes | NFR-USE-06 |
| 3.a-g | Documentation | Section 10 |
| 4.a-f | Development environment and tools | CON-01 to CON-06 |
| FW | Runtime / Simulation modes (Calibration mode removed from scope 02-Dec-2026) | FR-MODE-01 to 03, FR-SIM |
| FW | Calibration start and stop through CLI, values in EEPROM | Removed from scope (FR-CAL-01 to FR-CAL-05 removed) |
| FW | Thresholds stored in EEPROM, restored on power cycle | Not applicable: thresholds are backend-only (FR-THR-04) |
