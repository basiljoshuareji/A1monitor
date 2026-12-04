//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A bounded circular buffer of readings for the live graphs.
/// </summary>
/// <remarks>
/// Sized for the longest live window, 12 hours at one reading per second (43,200 points per
/// series), so memory stays flat however long the page is open. When it is full the oldest
/// reading is overwritten. Readings must be added in time order; an older or equal time is
/// ignored, which also removes duplicates when the history is refilled after a reconnect.
/// Each reading keeps the in-range flags that the backend decided, because the UI never
/// re-checks limits. A third flag tells that the user's manual simulation values were in use for the reading
/// (from Set in Simulation mode until Runtime mode), so the graphs can mark where that starts and ends. Index 0 is always the oldest reading. Pure logic, no browser calls.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
export class SampleBuffer {
  /** The number of readings that fit: 12 hours at one reading per second. */
  static readonly defaultCapacity = 12 * 60 * 60;

  private readonly times: Float64Array;
  private readonly temperatures: Float64Array;
  private readonly pressures: Float64Array;
  private readonly flags: Uint8Array;
  private start = 0;
  private size = 0;

  /// <summary>
  /// Creates an empty buffer.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="capacity">How many readings the buffer holds; at least 1.</param>
  /// <Exceptions>
  /// RangeError when the capacity is not a whole number of at least 1.
  /// </Exceptions>
  constructor(readonly capacity: number = SampleBuffer.defaultCapacity) {
    if (!Number.isInteger(capacity) || capacity < 1) {
      throw new RangeError('The capacity must be a whole number of at least 1.');
    }
    this.times = new Float64Array(capacity);
    this.temperatures = new Float64Array(capacity);
    this.pressures = new Float64Array(capacity);
    this.flags = new Uint8Array(capacity);
  }

  /** The number of readings that are stored now. */
  get count(): number {
    return this.size;
  }

  /** The time of the newest reading in milliseconds, or null when the buffer is empty. */
  get newestTime(): number | null {
    return this.size === 0 ? null : this.timeAt(this.size - 1);
  }

  /** The time of the oldest reading in milliseconds, or null when the buffer is empty. */
  get oldestTime(): number | null {
    return this.size === 0 ? null : this.timeAt(0);
  }

  /// <summary>
  /// Adds one reading at the end.
  /// </summary>
  /// <returns>True when the reading was added; false when it was older than or equal to the newest one.</returns>
  /// <param name="timeMs">The time in milliseconds since 1970 (UTC).</param>
  /// <param name="temperature">The temperature in degrees Celsius.</param>
  /// <param name="pressure">The pressure in mbar.</param>
  /// <param name="temperatureOk">The backend's flag: the temperature was in range.</param>
  /// <param name="pressureOk">The backend's flag: the pressure was in range.</param>
  /// <param name="simulation">True when the manual simulation values were in use for the reading.</param>
  /// <Exceptions>
  /// None. Values that are not finite numbers are ignored and false is returned.
  /// </Exceptions>
  push(timeMs: number, temperature: number, pressure: number, temperatureOk: boolean, pressureOk: boolean, simulation = false): boolean {
    if (!Number.isFinite(timeMs) || !Number.isFinite(temperature) || !Number.isFinite(pressure)) {
      return false;
    }
    const newest = this.newestTime;
    if (newest !== null && timeMs <= newest) {
      return false;
    }

    let slot: number;
    if (this.size < this.capacity) {
      slot = (this.start + this.size) % this.capacity;
      this.size++;
    } else {
      slot = this.start;
      this.start = (this.start + 1) % this.capacity;
    }
    this.times[slot] = timeMs;
    this.temperatures[slot] = temperature;
    this.pressures[slot] = pressure;
    this.flags[slot] = (temperatureOk ? 1 : 0) | (pressureOk ? 2 : 0) | (simulation ? 4 : 0);
    return true;
  }

  /// <summary>
  /// Empties the buffer.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  clear(): void {
    this.start = 0;
    this.size = 0;
  }

  /// <summary>
  /// Gives the time of a reading.
  /// </summary>
  /// <returns>The time in milliseconds.</returns>
  /// <param name="index">0 is the oldest reading.</param>
  /// <Exceptions>
  /// RangeError when the index is outside the stored readings.
  /// </Exceptions>
  timeAt(index: number): number {
    return this.times[this.slotOf(index)];
  }

  /// <summary>
  /// Gives the value of one quantity at a reading.
  /// </summary>
  /// <returns>The temperature in degrees Celsius or the pressure in mbar.</returns>
  /// <param name="index">0 is the oldest reading.</param>
  /// <param name="quantity">Which quantity.</param>
  /// <Exceptions>
  /// RangeError when the index is outside the stored readings.
  /// </Exceptions>
  valueAt(index: number, quantity: 'temperature' | 'pressure'): number {
    const slot = this.slotOf(index);
    return quantity === 'temperature' ? this.temperatures[slot] : this.pressures[slot];
  }

  /// <summary>
  /// Tells whether one quantity was in range at a reading, as decided by the backend.
  /// </summary>
  /// <returns>True when it was in range.</returns>
  /// <param name="index">0 is the oldest reading.</param>
  /// <param name="quantity">Which quantity.</param>
  /// <Exceptions>
  /// RangeError when the index is outside the stored readings.
  /// </Exceptions>
  okAt(index: number, quantity: 'temperature' | 'pressure'): boolean {
    const bit = quantity === 'temperature' ? 1 : 2;
    return (this.flags[this.slotOf(index)] & bit) !== 0;
  }

  /// <summary>
  /// Tells whether the manual simulation values were in use for a reading.
  /// </summary>
  /// <returns>True when they were.</returns>
  /// <param name="index">0 is the oldest reading.</param>
  /// <Exceptions>
  /// RangeError when the index is outside the stored readings.
  /// </Exceptions>
  simulationAt(index: number): boolean {
    return (this.flags[this.slotOf(index)] & 4) !== 0;
  }

  /// <summary>
  /// Finds the index of the first reading at or after a time (a binary search).
  /// </summary>
  /// <returns>The index, or the count when every reading is older than the time.</returns>
  /// <param name="timeMs">The time in milliseconds.</param>
  /// <Exceptions>None.</Exceptions>
  lowerBound(timeMs: number): number {
    let low = 0;
    let high = this.size;
    while (low < high) {
      const middle = (low + high) >>> 1;
      if (this.timeAt(middle) < timeMs) {
        low = middle + 1;
      } else {
        high = middle;
      }
    }
    return low;
  }

  private slotOf(index: number): number {
    if (!Number.isInteger(index) || index < 0 || index >= this.size) {
      throw new RangeError('The index is outside the stored readings.');
    }
    return (this.start + index) % this.capacity;
  }
}
