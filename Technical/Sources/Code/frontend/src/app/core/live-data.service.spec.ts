import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ApiService, toApiError } from './api.service';
import { LiveDataService } from './live-data.service';
import { AlarmEvent, AppSettings, Sample } from './models';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the UI's shared state and for how failures reach the user: friendly messages from
/// the backend, a plain message when the backend is not running, and the stale and buzzer rules.
/// </summary>
/// <remarks>
/// The SignalR connection is not started in these tests; the state is set directly and the
/// HTTP calls are answered by a test controller.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
describe('LiveDataService and ApiService', () => {
  let live: LiveDataService;
  let http: HttpTestingController;

  const settings = (rate = 1): AppSettings => ({
    connection: { portName: 'COM15', baudRate: 9600, dataBits: 8, parity: 'None', stopBits: 'One' },
    mode: 'Runtime',
    acquisitionRateSeconds: rate,
    temperature: { low: 15, high: 50 },
    pressure: { low: 300, high: 1100 },
    display: { temperatureWindowMinutes: 60, pressureWindowMinutes: 60 },
  });

  const sample = (iso: string): Sample => ({
    id: 1,
    timestampUtc: iso,
    temperature: 25,
    pressure: 650,
    mode: 'Runtime',
    manualValues: false,
    temperatureInRange: true,
    pressureInRange: true,
    tempLow: 15,
    tempHigh: 50,
    presLow: 300,
    presHigh: 1100,
  });

  const alarm = (id: number, acknowledged: boolean): AlarmEvent => ({
    id,
    startUtc: '2026-12-02T09:00:00Z',
    endUtc: null,
    quantity: 'Temperature',
    type: 'High',
    value: 55,
    limit: 50,
    acknowledged,
  });

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    live = TestBed.inject(LiveDataService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('is not stale before any reading and when disconnected', () => {
    expect(live.stale()).toBe(false);

    live.connection.set({ state: 'Disconnected', mode: 'Unknown', portName: null, message: null, deviceAnswering: true });
    live.latest.set(sample('2026-12-02T09:00:00Z'));
    live.now.set(Date.parse('2026-12-02T09:10:00Z'));

    expect(live.stale()).toBe(false);
  });

  it('is stale when no reading arrived for three acquisition intervals while connected', () => {
    live.connection.set({ state: 'Connected', mode: 'Runtime', portName: 'COM15', message: null, deviceAnswering: true });
    live.settings.set(settings(1));
    live.latest.set(sample('2026-12-02T09:00:00Z'));

    live.now.set(Date.parse('2026-12-02T09:00:02Z'));
    expect(live.stale()).toBe(false);

    live.now.set(Date.parse('2026-12-02T09:00:04Z'));
    expect(live.stale()).toBe(true);
  });

  it('waits longer before it is stale when the rate is slower', () => {
    live.connection.set({ state: 'Connected', mode: 'Runtime', portName: 'COM15', message: null, deviceAnswering: true });
    live.settings.set(settings(5));
    live.latest.set(sample('2026-12-02T09:00:00Z'));

    live.now.set(Date.parse('2026-12-02T09:00:14Z'));
    expect(live.stale()).toBe(false);

    live.now.set(Date.parse('2026-12-02T09:00:16Z'));
    expect(live.stale()).toBe(true);
  });

  it('shows the buzzer while any alarm is active, even an acknowledged one', () => {
    expect(live.buzzerOn()).toBe(false);

    live.activeAlarms.set([alarm(1, true)]);

    expect(live.buzzerOn()).toBe(true);
    expect(live.unacknowledged()).toHaveLength(0);
  });

  it('shows the banner only for alarms that are not acknowledged, and a new one shows again', () => {
    live.activeAlarms.set([alarm(1, true), alarm(2, false)]);

    expect(live.unacknowledged().map((a) => a.id)).toEqual([2]);
  });

  it('gives the backend messages to the user when a limit is refused', async () => {
    const result = live.applyThresholds({ low: 40, high: 20 }, { low: 400, high: 900 });
    http.expectOne('/api/settings/thresholds').flush(
      { title: 'The request is not valid.', status: 400, detail: 'A. B.', errors: ['A.', 'B.'] },
      { status: 400, statusText: 'Bad Request' },
    );

    expect(await result).toEqual({ ok: false, errors: ['A.', 'B.'] });
  });

  it('uses the new settings when the backend accepts them', async () => {
    const result = live.applyRate(3);
    http.expectOne('/api/settings/rate').flush(settings(3));

    expect(await result).toEqual({ ok: true });
    expect(live.settings()?.acquisitionRateSeconds).toBe(3);
  });

  it('says in plain words that the backend is not running', async () => {
    const result = live.disconnect();
    http.expectOne('/api/connection/disconnect').error(new ProgressEvent('error'), { status: 0 });

    const outcome = await result;
    expect(outcome.ok).toBe(false);
    expect(outcome.ok ? [] : outcome.errors).toEqual(['The backend cannot be reached. Please check that it is running.']);
  });

  it('shows a failed mode change as the device message', async () => {
    const result = live.setMode('Simulation');
    http.expectOne('/api/mode').flush(
      { title: 'The device cannot do that now.', status: 409, detail: 'The device is not connected. Please connect first.' },
      { status: 409, statusText: 'Conflict' },
    );

    expect(await result).toEqual({ ok: false, errors: ['The device is not connected. Please connect first.'] });
  });

  it('shows the same notice only once and keeps at most four', () => {
    live.addNotice('Warning', 'The database is not available.');
    live.addNotice('Warning', 'The database is not available.');
    expect(live.notices()).toHaveLength(1);

    ['a', 'b', 'c', 'd', 'e'].forEach((m) => live.addNotice('Warning', m));
    expect(live.notices()).toHaveLength(4);
    expect(live.notices().map((n) => n.message)).toEqual(['b', 'c', 'd', 'e']);
  });

  it('drops the newest reading when the device stops answering, although the port stays open', () => {
    live.onSample(sample('2026-12-04T08:00:00Z'));

    live.onConnectionState({ state: 'Connected', mode: 'Unknown', portName: 'COM15', message: 'The device is not answering.', deviceAnswering: false });

    expect(live.latest()).toBeNull();
    expect(live.connection().state).toBe('Connected');
    expect(live.connection().deviceAnswering).toBe(false);
  });

  it('keeps the newest reading while the device answers, and drops it when the device is disconnected', () => {
    live.onSample(sample('2026-12-04T08:00:00Z'));
    live.onConnectionState({ state: 'Connected', mode: 'Runtime', portName: 'COM15', message: null, deviceAnswering: true });

    expect(live.latest()).not.toBeNull();

    live.onConnectionState({ state: 'Disconnected', mode: 'Unknown', portName: 'COM15', message: null, deviceAnswering: true });

    expect(live.latest()).toBeNull();
  });

  it('tells when the port is open but the device does not answer', () => {
    live.connection.set({ state: 'Connected', mode: 'Runtime', portName: 'COM15', message: null, deviceAnswering: true });
    expect(live.deviceNotAnswering()).toBe(false);

    live.connection.set({ state: 'Connected', mode: 'Unknown', portName: 'COM15', message: null, deviceAnswering: false });
    expect(live.deviceNotAnswering()).toBe(true);

    live.connection.set({ state: 'Disconnected', mode: 'Unknown', portName: 'COM15', message: null, deviceAnswering: false });
    expect(live.deviceNotAnswering()).toBe(false);
  });

  it('shows errors as pop-ups and warnings and information as banners', () => {
    live.addNotice('Error', 'The device did not answer in time.');
    live.addNotice('Warning', 'The database is not available.');
    live.addNotice('Info', 'The database is available again.');

    expect(live.popups().map((n) => n.message)).toEqual(['The device did not answer in time.']);
    expect(live.banners().map((n) => n.message)).toEqual(['The database is not available.', 'The database is available again.']);
  });

  it('shows a connection problem as one error pop-up, even when the failed button press reports the same text', () => {
    const text = 'The device did not answer in time. Please check the cable and the connection settings.';

    live.onConnectionState({ state: 'Error', mode: 'Unknown', portName: 'COM15', message: text, deviceAnswering: true });
    live.addNotice('Error', text);

    expect(live.popups().map((n) => n.message)).toEqual([text]);
  });

  it('removes a dismissed notice', () => {
    live.addNotice('Error', 'Something happened.');
    const id = live.notices()[0].id;

    live.dismissNotice(id);

    expect(live.notices()).toHaveLength(0);
  });

  it('turns an unknown failure into a plain message without technical text', () => {
    const error = toApiError(new Error('TypeError: x is not a function at line 42'));

    expect(error.message).toBe('Something went wrong. Please try again.');
    expect(error.message).not.toMatch(/TypeError|line 42/);
  });

  it('builds the archive query with ISO times and the chosen colour mode', async () => {
    const api = TestBed.inject(ApiService);
    const from = new Date('2026-12-02T09:00:00Z');
    const to = new Date('2026-12-02T10:00:00Z');

    const promise = api.getArchive(from, to, 500, 'current');
    const request = http.expectOne((r) => r.url.startsWith('/api/archive/samples'));
    request.flush({ fromUtc: '', toUtc: '', mode: 'Current', sampleCount: 0, points: [] });
    await promise;

    expect(request.request.url).toContain('from=2026-12-02T09%3A00%3A00.000Z');
    expect(request.request.url).toContain('maxPoints=500');
    expect(request.request.url).toContain('thresholds=current');
  });
});
