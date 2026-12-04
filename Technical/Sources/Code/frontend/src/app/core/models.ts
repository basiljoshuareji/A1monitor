//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The shapes of the JSON that the backend sends and receives (REST and SignalR).
/// </summary>
/// <remarks>
/// They mirror the C# models in the backend. Enums travel as text. Times are ISO 8601
/// strings in UTC (for example "2026-12-02T09:15:03.412Z"). Pressure is in mbar, the same
/// value as hPa. The in-range flags are decided in the backend; the UI never re-checks limits.
/// </remarks>
//////////////////////////////////////////////////////////////////////////

/** The device mode. Unknown means "not known yet" or a mode the software does not drive. */
export type DeviceMode = 'Unknown' | 'Runtime' | 'Simulation';

/** The connection state that is always visible to the user. */
export type ConnectionState = 'Disconnected' | 'Connecting' | 'Connected' | 'Error';

export type Parity = 'None' | 'Odd' | 'Even' | 'Mark' | 'Space';
export type StopBits = 'One' | 'OnePointFive' | 'Two';

/** The connection status: state, the device's real mode, the port and a friendly message. */
export interface ConnectionStatus {
  state: ConnectionState;
  mode: DeviceMode;
  portName: string | null;
  message: string | null;
  /** False while the port is open (state Connected) but the device does not answer, for example after it was disconnected on its side. */
  deviceAnswering: boolean;
}

/** One reading of temperature and pressure with the limits that applied at that time. */
export interface Sample {
  id: number;
  timestampUtc: string;
  temperature: number;
  pressure: number;
  mode: DeviceMode;
  /** True while the user's manual simulation values were in use (from Set in Simulation mode until Runtime mode). */
  manualValues: boolean;
  temperatureInRange: boolean;
  pressureInRange: boolean;
  tempLow: number;
  tempHigh: number;
  presLow: number;
  presHigh: number;
}

export type AlarmQuantity = 'Temperature' | 'Pressure';
export type AlarmType = 'Low' | 'High';

/** One alarm, from the moment a value left its range until it came back (endUtc is null while active). */
export interface AlarmEvent {
  id: number;
  startUtc: string;
  endUtc: string | null;
  quantity: AlarmQuantity;
  type: AlarmType;
  value: number;
  limit: number;
  acknowledged: boolean;
}

export interface ThresholdSettings {
  low: number;
  high: number;
}

export interface ConnectionSettings {
  portName: string;
  baudRate: number;
  dataBits: number;
  parity: Parity;
  stopBits: StopBits;
}

/** All user settings, as saved in settings.json. */
export interface AppSettings {
  connection: ConnectionSettings;
  mode: DeviceMode;
  acquisitionRateSeconds: number;
  temperature: ThresholdSettings;
  pressure: ThresholdSettings;
  display: { temperatureWindowMinutes: number; pressureWindowMinutes: number };
}

/** The measuring ranges and allowed choices that settings are checked against (from the backend). */
export interface SettingsLimits {
  temperatureMin: number;
  temperatureMax: number;
  pressureMin: number;
  pressureMax: number;
  rateMinSeconds: number;
  rateMaxSeconds: number;
  graphWindowMinutes: number[];
}

/** The answer of GET /api/settings. */
export interface SettingsResponse {
  settings: AppSettings;
  warning: string | null;
  limits: SettingsLimits;
}

/** The answer of GET /api/live/state: what a page needs straight after it loads. */
export interface LiveState {
  connection: ConnectionStatus;
  latestSample: Sample | null;
  activeAlarms: AlarmEvent[];
  databaseAvailable: boolean;
}

/** One point of the archive answer: a sample or a bucket of samples. */
export interface ArchivePoint {
  timestampUtc: string;
  count: number;
  temperatureMin: number;
  temperatureAvg: number;
  temperatureMax: number;
  pressureMin: number;
  pressureAvg: number;
  pressureMax: number;
  temperatureInRange: boolean;
  pressureInRange: boolean;
  tempLow: number;
  tempHigh: number;
  presLow: number;
  presHigh: number;
  /** True when any sample of the point was taken while the user's manual simulation values were in use. */
  simulation: boolean;
}

export interface ArchiveResult {
  fromUtc: string;
  toUtc: string;
  mode: 'Stored' | 'Current';
  sampleCount: number;
  points: ArchivePoint[];
}

/** The body of POST /api/connection/connect. */
export interface ConnectRequest {
  portName: string;
  baudRate: number;
  dataBits: number;
  parity: Parity;
  stopBits: StopBits;
}

export type NoticeLevel = 'Info' | 'Warning' | 'Error';

/** A message for the user, shown in the notice area and dismissible. */
export interface Notice {
  id: number;
  level: NoticeLevel;
  message: string;
}

/** The two measured quantities. */
export type Quantity = 'temperature' | 'pressure';
