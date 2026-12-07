# Interfaces

Interfaces declared in `Technical/Sources/Code`, listed with their parameters and a short description of what each is used for.

**Contents**

1. [Backend interfaces (C#)](#1-backend-interfaces-c)
   - [IAlarmRepository](#ialarmrepository) · [ISampleRepository](#isamplerepository) · [IDeviceProtocol](#ideviceprotocol) · [ISerialDevice](#iserialdevice) · [IPortLister](#iportlister) · [ILiveNotifier](#ilivenotifier) · [ISettingsStore](#isettingsstore)
2. [Frontend interfaces (TypeScript)](#2-frontend-interfaces-typescript)

---

## 1. Backend interfaces (C#)

Location: `backend/src/A1.Monitor.Core`. These interfaces keep the services independent of SQL Server, the serial port, SignalR and the file system, so each can be replaced by a fake in tests.

### IAlarmRepository

`Data/IAlarmRepository.cs` — Stores and reads alarm events (FR-ALM-03, FR-ALM-04).

| Member | Parameters | Returns | Purpose |
|---|---|---|---|
| `SaveAsync` | `AlarmEvent alarm` – the alarm to store<br>`CancellationToken cancellationToken` – cancels the save (default) | `Task` | Adds the alarm when it has no Id yet, otherwise updates its row. |
| `GetRangeAsync` | `DateTime fromUtc` – start of range, included<br>`DateTime toUtc` – end of range, included<br>`CancellationToken cancellationToken` (default) | `Task<IReadOnlyList<AlarmEvent>>` | Reads alarms that started in the range, newest first. |
| `AcknowledgeAsync` | `long id` – the alarm's Id<br>`CancellationToken cancellationToken` (default) | `Task<bool>` | Marks an alarm as acknowledged and keeps the history. Returns `false` if the Id does not exist. |

### ISampleRepository

`Data/ISampleRepository.cs` — Stores and reads temperature/pressure samples (FR-DAT-01, FR-DAT-03).

| Member | Parameters | Returns | Purpose |
|---|---|---|---|
| `AddAsync` | `Sample sample` – the sample to store<br>`CancellationToken cancellationToken` (default) | `Task` | Saves one sample; its Id is set afterwards. |
| `GetRangeAsync` | `DateTime fromUtc` – start of range, included<br>`DateTime toUtc` – end of range, included<br>`int limit` – maximum rows to return<br>`CancellationToken cancellationToken` (default) | `Task<IReadOnlyList<Sample>>` | Reads the samples in the range, oldest first, at most `limit` items. |

> Calls can fail when the database is down. The acquisition loop catches this and carries on (FR-DAT-05).

### IDeviceProtocol

`Device/IDeviceProtocol.cs` — Builds command lines for the device and parses its replies. It is the only place that knows the text of the firmware CLI. Commands are built only from typed values, so no extra command can be injected (NFR-SEC-03). Thresholds have no device commands; they are kept and checked in the backend only.

**Command builders**

| Member | Parameters | Returns | Purpose |
|---|---|---|---|
| `FormatSetMode` | `DeviceMode mode` – Runtime or Simulation | `string` | Builds `set runtimeMode` / `set simulationMode`. |
| `FormatGetMode` | – | `string` | Builds `get mode`. |
| `FormatGetTemperature` | – | `string` | Builds `get temperature C`. |
| `FormatGetPressure` | – | `string` | Builds `get pressure mbar`. |
| `FormatSetTemperature` | `double celsius` – temperature in °C | `string` | Builds `set temperature <value> C` (Simulation mode). |
| `FormatSetPressure` | `double mbar` – pressure in mbar | `string` | Builds `set pressure <value> mbar` (Simulation mode). |
| `FormatSetTemperatureUnit` | `TemperatureUnit unit` | `string` | Builds `set temperatureUnit C\|F`. |
| `FormatSetPressureUnit` | `PressureUnit unit` | `string` | Builds `set pressureUnit psi\|mbar`. |
| `FormatSetBuzzer` | `bool on` – `true` for on, `false` for off | `string` | Builds `set buzzer on\|off`. |
| `FormatGetAlarmStatus` | – | `string` | Builds `get alarmStatus`. |

**Reply parsers**

| Member | Parameters | Returns | Purpose |
|---|---|---|---|
| `Parse` | `string? line` – received line without terminator | `DeviceMessage` | Turns a line into an `AckMessage`, `ResponseMessage`, `NotificationMessage` or `InvalidMessage`; never null. |
| `TryGetMode` | `ResponseMessage response`<br>`out DeviceMode mode` | `bool` | Reads the mode from the answer to `get mode`. |
| `TryGetTemperatureCelsius` | `ResponseMessage response`<br>`out double celsius` | `bool` | Reads a temperature answer and converts it to °C. |
| `TryGetPressureMbar` | `ResponseMessage response`<br>`out double mbar` | `bool` | Reads a pressure answer and converts it to mbar. |
| `TryGetAlarmStatus` | `ResponseMessage response`<br>`out AlarmStatus status` | `bool` | Reads the three alarm flags from the answer to `get alarmStatus`. |

### ISerialDevice

`Device/ISerialDevice.cs` — Extends `IDisposable`. A line-based serial connection to the real device or to the simulator/MockDevice. Lines go in and out without terminator; the implementation adds and removes it. Everything above this interface does not know whether the other end is a real port or a mock.

| Member | Kind | Parameters | Returns / Type | Purpose |
|---|---|---|---|---|
| `IsConnected` | Property | – | `bool` | True while the connection is open. |
| `LineReceived` | Event | `string` – the line, without terminator | `Action<string>?` | Raised for every complete line received. May be raised on a background thread. |
| `ConnectionLost` | Event | `string` – reason | `Action<string>?` | Raised when the connection drops without a disconnect request. |
| `ConnectAsync` | Method | `ConnectionSettings settings` – serial port parameters<br>`CancellationToken cancellationToken` (default) | `Task` | Opens the connection. |
| `DisconnectAsync` | Method | – | `Task` | Closes the connection and releases the port. Safe when not connected. |
| `SendLineAsync` | Method | `string line` – line without terminator, built by `IDeviceProtocol`<br>`CancellationToken cancellationToken` (default) | `Task` | Sends one line to the device. |

### IPortLister

`Device/IPortLister.cs` — Lists the serial ports that exist on this PC (FR-CONN-01, refresh). Behind an interface so API tests do not depend on the machine's ports.

| Member | Parameters | Returns | Purpose |
|---|---|---|---|
| `GetPortNames` | – | `IReadOnlyList<string>` | Current port names such as `COM3`, in natural order (COM2 before COM10). |

### ILiveNotifier

`Live/ILiveNotifier.cs` — Sends live events to the UI. The real implementation uses SignalR. A failing notifier must never stop monitoring, so implementations catch their own errors.

| Member | Parameters | Wire event | Purpose |
|---|---|---|---|
| `SampleAsync` | `Sample sample` | `sample` | Sends a new sample. |
| `AlarmAsync` | `AlarmChange change` | `alarm` | Sends an alarm start or end. |
| `ConnectionStateAsync` | `ConnectionStatus status` | `connectionState` | Sends the connection status. |
| `ModeChangedAsync` | `DeviceMode mode` | `modeChanged` | Sends the device's real mode. |
| `ConfigChangedAsync` | `AppSettings settings` | `configChanged` | Sends the settings after a change. |
| `ErrorAsync` | `NoticeLevel level` – how serious<br>`string message` – friendly text | `error` | Sends a message for the user. |

All members return `Task`.

### ISettingsStore

`Settings/ISettingsStore.cs` — Loads and saves the user settings. Keeps file access behind an interface so services can be tested with a fake store. The real implementation writes `settings.json`.

| Member | Kind | Parameters | Returns / Type | Purpose |
|---|---|---|---|---|
| `FilePath` | Property | – | `string` | Full path of the settings file. |
| `Load` | Method | – | `SettingsLoadResult` | Loads the settings; returns defaults plus a warning if the file is missing or corrupt. |
| `Save` | Method | `AppSettings settings` – the settings to save | `void` | Saves the settings. Throws `ArgumentNullException` for null, `IOException` if it cannot be written. |
| `Reset` | Method | – | `AppSettings` | Writes the built-in defaults to the file and returns them. |

---

## 2. Frontend interfaces (TypeScript)

Location: `frontend/src/app`. These are data-shape interfaces (no methods).

### `core/models.ts`

The shapes of the JSON that the backend sends and receives (REST and SignalR). They mirror the C# models. Enums travel as text; times are ISO 8601 UTC strings.

| Interface | Parameters (fields) | Purpose |
|---|---|---|
| `ConnectionStatus` | `state: ConnectionState`<br>`mode: DeviceMode`<br>`portName: string \| null`<br>`message: string \| null` | Connection state, the device's real mode, the port and a friendly message. |
| `Sample` | `id: number`<br>`timestampUtc: string`<br>`temperature: number`<br>`pressure: number`<br>`currentMa: number`<br>`mode: DeviceMode`<br>`temperatureInRange: boolean`<br>`pressureInRange: boolean`<br>`tempLow: number`<br>`tempHigh: number`<br>`presLow: number`<br>`presHigh: number` | One reading of temperature and pressure with the limits that applied at that time. |
| `AlarmEvent` | `id: number`<br>`startUtc: string`<br>`endUtc: string \| null`<br>`quantity: AlarmQuantity`<br>`type: AlarmType`<br>`value: number`<br>`limit: number`<br>`acknowledged: boolean` | One alarm, from the moment a value left its range until it came back (`endUtc` is null while active). |
| `ThresholdSettings` | `low: number`<br>`high: number` | Low and high limit of one quantity. |
| `ConnectionSettings` | `portName: string`<br>`baudRate: number`<br>`dataBits: number`<br>`parity: Parity`<br>`stopBits: StopBits` | Serial port parameters. |
| `AppSettings` | `connection: ConnectionSettings`<br>`mode: DeviceMode`<br>`acquisitionRateSeconds: number`<br>`temperature: ThresholdSettings`<br>`pressure: ThresholdSettings`<br>`currentLoop: { lowHpa: number; highHpa: number }`<br>`display: { graphWindowMinutes: number }` | All user settings, as saved in `settings.json`. |
| `SettingsLimits` | `temperatureMin`, `temperatureMax`, `pressureMin`, `pressureMax`, `rateMinSeconds`, `rateMaxSeconds`: `number`<br>`graphWindowMinutes: number[]` | Measuring ranges and allowed choices that settings are checked against. |
| `SettingsResponse` | `settings: AppSettings`<br>`warning: string \| null`<br>`limits: SettingsLimits` | Answer of `GET /api/settings`. |
| `LiveState` | `connection: ConnectionStatus`<br>`latestSample: Sample \| null`<br>`activeAlarms: AlarmEvent[]`<br>`databaseAvailable: boolean` | Answer of `GET /api/live/state`: what a page needs right after it loads. |
| `ArchivePoint` | `timestampUtc: string`<br>`count: number`<br>`temperatureMin`, `temperatureAvg`, `temperatureMax`, `pressureMin`, `pressureAvg`, `pressureMax`: `number`<br>`temperatureInRange`, `pressureInRange`: `boolean`<br>`tempLow`, `tempHigh`, `presLow`, `presHigh`: `number` | One point of the archive answer: a sample or a bucket of samples. |
| `ArchiveResult` | `fromUtc: string`<br>`toUtc: string`<br>`mode: 'Stored' \| 'Current'`<br>`sampleCount: number`<br>`points: ArchivePoint[]` | The archive answer for a time range. |
| `ConnectRequest` | `portName: string`<br>`baudRate: number`<br>`dataBits: number`<br>`parity: Parity`<br>`stopBits: StopBits` | Body of `POST /api/connection/connect`. |
| `Notice` | `id: number`<br>`level: NoticeLevel`<br>`message: string` | A dismissible message for the user, shown in the notice area. |

### Other frontend interfaces

| Interface | File | Parameters (fields) | Purpose |
|---|---|---|---|
| `DisplayPoint` | `core/decimate.ts` | `time: number`<br>`value: number`<br>`ok: boolean` | One point to draw on a graph. A `NaN` value is a break in the line. |
| `SplitSeries` | `core/split-series.ts` | `inRange: SeriesEntry[]`<br>`outOfRange: SeriesEntry[]` | Data for the green (in range) and red (out of range) series of a graph. |
| `ViewRange` | `core/zoom.ts` | `from: number`<br>`to: number` | A time range in milliseconds since 1970 (UTC), used for zooming and panning. |
| `ZoomRequest` | `features/live-graphs/monitor-chart.component.ts` | `anchorMs: number` – time under the cursor<br>`factor: number` – below 1 zooms in, above 1 zooms out | A zoom asked for with the mouse wheel. |
