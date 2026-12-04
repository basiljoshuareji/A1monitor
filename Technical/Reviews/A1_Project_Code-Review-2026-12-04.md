# Code review, 04-Dec-2026 (round 2)

Result of `/code-review` on branch `friday`, run after the fixes for the three important findings of round 1
(live graph gap threshold, `MarkDeviceSilentAsync` race, refusals counted as silence).

**6 findings: 2 Important, 4 Nit.**

| # | Severity | File | Short summary |
|---|----------|------|---------------|
| 1 | Important | `backend/src/A1.Monitor.Infrastructure/Services/DeviceSessionService.cs:316` | A lost cable can be reported as CONNECTED |
| 2 | Important | `backend/src/A1.Monitor.Infrastructure/Services/AcquisitionService.cs:281` | Five timeouts in a row tear down state, including held simulation values |
| 3 | Nit | `backend/src/A1.Monitor.Infrastructure/Data/Migrations/20261204042853_AddIstViews.cs:14` | `SamplesIst` view omits `ManualValues` |
| 4 | Nit | `backend/src/A1.Monitor.Api/Controllers/HealthController.cs:68` | Hard-coded device type; dead `Device:Type` setting remains |
| 5 | Nit | `frontend/src/app/core/live-data.service.ts:349` | Connection error can show two pop-ups |
| 6 | Nit | `frontend/src/app/features/live-graphs/monitor-chart.component.ts:24` | Stray question comments in the source |

All paths are relative to `Technical/Sources/Code`, except the table above, which keeps the paths as reported.

---

## Important

### 1. A lost cable can be reported as CONNECTED

**File:** `backend/src/A1.Monitor.Infrastructure/Services/DeviceSessionService.cs:316`

`TryRestoreDeviceAsync` takes `before = Status`, probes the device, then calls `SetStatus(Connected, ...)` without
checking the state again. `OnConnectionLost` does not take `_exchangeLock`, so it can set Error while the probe is
running.

**Failure scenario:** The simulator is silent. The probe's `get mode` reply arrives just as the USB cable is pulled.
`OnConnectionLost` sets the status to Error, publishes it and raises Disconnected, which closes the alarms.
`TryRestoreDeviceAsync` then overwrites the status with Connected/Runtime and answering = true, publishes CONNECTED and
calls `RememberMode`. The UI shows CONNECTED on a dead port until the next poll fails.

**Fix:** Do the same check under `_stateLock` as in `MarkDeviceSilentAsync`, and apply `Connected` only if the status is
still `Connected` with `DeviceAnswering == false`.

### 2. Five timeouts in a row tear down the state, including the held simulation values

**File:** `backend/src/A1.Monitor.Infrastructure/Services/AcquisitionService.cs:281`

Any five timeouts in a row now mark the device as not answering. This closes all alarms, clears the live state and
drops the held simulation values and the mode (Unknown). Before, five failures only raised a notice. A slow or briefly
busy device at a 1 s rate trips it after about 5 s. The old non-fatal warning is gone.

**Failure scenario:** The user is in Simulation mode with manual values held. The device misses five consecutive
timed-out polls, for example because the simulator window is busy. The held values are dropped, the status becomes
Unknown, active alarms are closed (saved with an end time) and the Live view is cleared. After recovery the device is
forced back to Runtime, so the user's manual simulation is lost without a message.

**Fix:** Make `FailuresBeforeNoAnswer` large enough for real devices and confirm with a probe before tearing down the
state. Alternatively, keep the held values across a silent period.

---

## Nit

### 3. `SamplesIst` view omits `ManualValues`

**File:** `backend/src/A1.Monitor.Infrastructure/Data/Migrations/20261204042853_AddIstViews.cs:14`

The `SamplesIst` view has a fixed column list. It was written before `ManualValues` existed, and the later
`AddManualValuesFlag` migration does not touch it. The view never shows `ManualValues`.

**Failure scenario:** Someone reads `SELECT * FROM dbo.SamplesIst` to audit a Simulation session. The rows where manual
values were used cannot be told apart from the rows that the device reported.

**Fix:** Recreate `SamplesIst` in `AddManualValuesFlag` (or in a new migration) with `ManualValues` added, and drop and
recreate it in `Down`.

### 4. Hard-coded device type in the health response

**File:** `backend/src/A1.Monitor.Api/Controllers/HealthController.cs:68`

The device type in the health response is now the fixed text "SerialPort". The `Device:Type` section is still in
`appsettings.json` (lines 10 to 12) and is now ignored.

**Failure scenario:** A developer or run script still sets `Device__Type=Mock` for a demo. The app starts with the real
serial port, `/api/health` reports "SerialPort", and no log line says that the setting is dead.

**Fix:** Remove the `Device` section from `appsettings.json`, and either drop the field from the health response or
derive it from the registered `ISerialDevice` type.

### 5. Connection error can show two pop-ups

**File:** `frontend/src/app/core/live-data.service.ts:349`

A connection Error now shows as an error pop-up that has to be dismissed, and the inline message in the connection
panel was removed. The pop-up comes from SignalR through `onConnectionState`, and the connection panel also adds a
separate `addNotice('Error', result.errors.join(' '))` for the same failure. Duplicates are found by the exact message
text, so two different texts give two pop-ups. The first status fetch and the `connect()` REST result bypass
`onConnectionState`, so an Error status obtained that way shows nothing.

**Failure scenario:** Connect fails on a busy COM port. The hub pushes the status message "The port COM15 could not be
opened." and the REST error list joins to different wording. Two stacked amber pop-ups appear, and each needs an OK
press.

**Fix:** Use one path for the pop-up, for example only the `onConnectionState` text, or make both texts the same.

### 6. Stray question comments in the source

**File:** `frontend/src/app/features/live-graphs/monitor-chart.component.ts:24`

A stray, unclear question was left as a comment: `const wheelSensitivity = 0.002; // two turns is one second?`. It
states nothing that can be checked, and `CLAUDE.md` asks for documented, precise comments. `Program.cs` also gained two
throw-away comments (`//logs are not saved for testing` and `// to write tests, making this class public`) outside the
framed header style.

**Failure scenario:** A reader cannot tell whether 0.002 is correct or an open question.

**Fix:** Replace the comments with a precise comment, or remove them.
