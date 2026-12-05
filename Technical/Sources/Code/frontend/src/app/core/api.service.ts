import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import {
  AlarmEvent,
  AppSettings,
  ArchiveResult,
  ConnectRequest,
  ConnectionStatus,
  DeviceMode,
  LiveState,
  SettingsResponse,
  ThresholdSettings,
} from './models';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// An error from the backend or the network, with a message that is safe to show to the user.
/// </summary>
/// <remarks>
/// The backend answers problems as problem-details JSON with a short, friendly "detail" and, for
/// invalid input, a list "errors". A network failure (the backend is not running) gets its own
/// plain message. No stack traces or technical text ever reach the screen.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
export class ApiError extends Error {
  /// <summary>
  /// Creates the error.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="message">The friendly message.</param>
  /// <param name="status">The HTTP status; 0 when the backend could not be reached.</param>
  /// <param name="errors">One friendly message per problem; at least the message itself.</param>
  /// <Exceptions>None.</Exceptions>
  constructor(
    message: string,
    readonly status: number,
    readonly errors: string[],
  ) {
    super(message);
    this.name = 'ApiError';
  }
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Calls the backend's REST API. The only place in the UI that knows the routes.
/// </summary>
/// <remarks>
/// URLs are relative ("/api/..."), so the same code works with the development proxy and when
/// the backend serves the built UI. Every method returns a Promise and throws ApiError.
/// Times are sent as ISO 8601 strings in UTC.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);

  /// <summary>Lists the serial ports on the PC.</summary>
  /// <returns>The port names, for example ["COM1","COM15"].</returns>
  /// <Exceptions>ApiError when the call fails.</Exceptions>
  getPorts(): Promise<string[]> {
    return this.call(this.http.get<string[]>('/api/connection/ports'));
  }

  /// <summary>Connects to the device.</summary>
  /// <returns>The connection status after the device answered.</returns>
  /// <param name="request">The port parameters.</param>
  /// <Exceptions>ApiError, for example when the port cannot be opened.</Exceptions>
  connect(request: ConnectRequest): Promise<ConnectionStatus> {
    return this.call(this.http.post<ConnectionStatus>('/api/connection/connect', request));
  }

  /// <summary>Disconnects from the device.</summary>
  /// <returns>The connection status.</returns>
  /// <Exceptions>ApiError when the call fails.</Exceptions>
  disconnect(): Promise<ConnectionStatus> {
    return this.call(this.http.post<ConnectionStatus>('/api/connection/disconnect', {}));
  }

  /// <summary>Sets the device mode and reads it back.</summary>
  /// <returns>The connection status with the confirmed mode.</returns>
  /// <param name="mode">Runtime or Simulation.</param>
  /// <Exceptions>ApiError when not connected or the device refuses.</Exceptions>
  setMode(mode: DeviceMode): Promise<ConnectionStatus> {
    return this.call(this.http.put<ConnectionStatus>('/api/mode', { mode }));
  }

  /// <summary>Reads the settings, the limits they are checked against and the start-up warning.</summary>
  /// <returns>The settings response.</returns>
  /// <Exceptions>ApiError when the call fails.</Exceptions>
  getSettings(): Promise<SettingsResponse> {
    return this.call(this.http.get<SettingsResponse>('/api/settings'));
  }

  /// <summary>Saves the thresholds (kept in the backend only).</summary>
  /// <returns>The new settings.</returns>
  /// <param name="temperature">The temperature limits.</param>
  /// <param name="pressure">The pressure limits.</param>
  /// <Exceptions>ApiError with plain-word messages when a limit is not valid.</Exceptions>
  putThresholds(temperature: ThresholdSettings, pressure: ThresholdSettings): Promise<AppSettings> {
    return this.call(this.http.put<AppSettings>('/api/settings/thresholds', { temperature, pressure }));
  }

  /// <summary>Saves the acquisition rate.</summary>
  /// <returns>The new settings.</returns>
  /// <param name="seconds">The interval in seconds, 1 to 5.</param>
  /// <Exceptions>ApiError when the rate is not allowed.</Exceptions>
  putRate(seconds: number): Promise<AppSettings> {
    return this.call(this.http.put<AppSettings>('/api/settings/rate', { seconds }));
  }

  /// <summary>Saves the window of the live temperature graph, of the live pressure graph, or of both.</summary>
  /// <returns>The new settings.</returns>
  /// <param name="change">The window in minutes (30, 60 or 180) of each graph that changes; a graph that is left out keeps its window.</param>
  /// <Exceptions>ApiError when a window is not one of the options.</Exceptions>
  putDisplay(change: { temperatureWindowMinutes?: number; pressureWindowMinutes?: number }): Promise<AppSettings> {
    return this.call(this.http.put<AppSettings>('/api/settings/display', change));
  }

  /// <summary>Restores the built-in default settings.</summary>
  /// <returns>The default settings.</returns>
  /// <Exceptions>ApiError when the call fails.</Exceptions>
  resetSettings(): Promise<AppSettings> {
    return this.call(this.http.post<AppSettings>('/api/settings/reset', {}));
  }

  /// <summary>Sends manual temperature and pressure to the device (Simulation mode).</summary>
  /// <returns>Nothing when the device accepted both values.</returns>
  /// <param name="temperature">The temperature in degrees Celsius.</param>
  /// <param name="pressure">The pressure in mbar.</param>
  /// <Exceptions>ApiError for a value outside the range or when the device is not in Simulation mode.</Exceptions>
  async simulationInput(temperature: number, pressure: number): Promise<void> {
    await this.call(this.http.post<void>('/api/simulation/input', { temperature, pressure }));
    // goes to simulationController.cs (backend POST method)
  }

  /// <summary>Reads what a page needs straight after it loads.</summary>
  /// <returns>The connection status, the newest sample and the active alarms.</returns>
  /// <Exceptions>ApiError when the call fails.</Exceptions>
  getLiveState(): Promise<LiveState> {
    return this.call(this.http.get<LiveState>('/api/live/state'));
  }

  /// <summary>Reads archived data, reduced to a point budget and coloured in the backend.</summary>
  /// <returns>The points and an echo of the query.</returns>
  /// <param name="from">Start of the range.</param>
  /// <param name="to">End of the range.</param>
  /// <param name="maxPoints">The point budget, 10 to 20000.</param>
  /// <param name="thresholds">"stored" or "current" limits for the colour.</param>
  /// <Exceptions>ApiError for a bad range or when the database is not available.</Exceptions>
  getArchive(from: Date, to: Date, maxPoints: number, thresholds: 'stored' | 'current'): Promise<ArchiveResult> {
    const query = new URLSearchParams({
      from: from.toISOString(),
      to: to.toISOString(),
      maxPoints: String(maxPoints),
      thresholds,
    });
    return this.call(this.http.get<ArchiveResult>(`/api/archive/samples?${query.toString()}`));
  }

  /// <summary>Lists the alarms that are active now.</summary>
  /// <returns>The active alarms, oldest first.</returns>
  /// <Exceptions>ApiError when the call fails.</Exceptions>
  getActiveAlarms(): Promise<AlarmEvent[]> {
    return this.call(this.http.get<AlarmEvent[]>('/api/alarms/active'));
  }

  /// <summary>Lists the alarm history for a time range.</summary>
  /// <returns>The alarms that started in the range, newest first.</returns>
  /// <param name="from">Start of the range.</param>
  /// <param name="to">End of the range.</param>
  /// <Exceptions>ApiError when the database is not available.</Exceptions>
  getAlarms(from: Date, to: Date): Promise<AlarmEvent[]> {
    const query = new URLSearchParams({ from: from.toISOString(), to: to.toISOString() });
    return this.call(this.http.get<AlarmEvent[]>(`/api/alarms?${query.toString()}`));
  }

  /// <summary>Acknowledges one alarm. The history is kept.</summary>
  /// <returns>Nothing when done.</returns>
  /// <param name="id">The alarm's number.</param>
  /// <Exceptions>ApiError when the alarm does not exist.</Exceptions>
  async acknowledgeAlarm(id: number): Promise<void> {
    await this.call(this.http.post<void>(`/api/alarms/${id}/ack`, {}));
  }

  /// <summary>
  /// Runs one HTTP call and turns every failure into an ApiError with a friendly message.
  /// </summary>
  /// <returns>The answer of the call.</returns>
  /// <param name="request">The HTTP call.</param>
  /// <Exceptions>ApiError for any failure.</Exceptions>
  private async call<T>(request: Observable<T>): Promise<T> {
    try {
      return await firstValueFrom(request);
    } catch (error) {
      throw toApiError(error);
    }
  }
}

/// <summary>
/// Turns anything that was thrown by an HTTP call into an ApiError.
/// </summary>
/// <returns>An ApiError with a friendly message.</returns>
/// <param name="error">The thrown value.</param>
/// <Exceptions>None.</Exceptions>
export function toApiError(error: unknown): ApiError {
  if (error instanceof ApiError) {
    return error;
  }
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) {
      return new ApiError('The backend cannot be reached. Please check that it is running.', 0, [
        'The backend cannot be reached. Please check that it is running.',
      ]);
    }
    const body = error.error as { detail?: unknown; errors?: unknown } | null;
    const detail = typeof body?.detail === 'string' && body.detail.length > 0 ? body.detail : null;
    const list = Array.isArray(body?.errors) ? (body.errors as unknown[]).filter((e): e is string => typeof e === 'string') : [];
    const message = detail ?? 'Something went wrong. Please try again.';
    return new ApiError(message, error.status, list.length > 0 ? list : [message]);
  }
  return new ApiError('Something went wrong. Please try again.', -1, ['Something went wrong. Please try again.']);
}
