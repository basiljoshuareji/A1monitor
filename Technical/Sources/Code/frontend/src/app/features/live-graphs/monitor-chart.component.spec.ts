import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { DisplayPoint } from '../../core/decimate';
import { MonitorChartComponent } from './monitor-chart.component';

/** The options that the component gave to the fake chart, one entry for every setOption call. */
const drawn: Record<string, unknown>[] = [];

// Real ECharts needs a canvas, which the test browser (jsdom) does not have. The fake chart keeps
// the options that the component builds, so the test can check what would be drawn.
vi.mock('echarts/core', () => ({
  use: () => undefined,
  init: () => ({
    setOption: (option: Record<string, unknown>) => drawn.push(option),
    on: () => undefined,
    resize: () => undefined,
    dispose: () => undefined,
    getOption: () => ({}),
  }),
}));
vi.mock('echarts/charts', () => ({ LineChart: {} }));
vi.mock('echarts/components', () => ({ DataZoomInsideComponent: {}, GridComponent: {}, MarkAreaComponent: {}, MarkLineComponent: {}, TooltipComponent: {} }));
vi.mock('echarts/renderers', () => ({ CanvasRenderer: {} }));

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the chart component's drawing: the green and red lines, the neutral threshold
/// lines and the axes (FR-GRF-01, FR-GRF-02, FR-GRF-04). ECharts is replaced by a fake chart that
/// records the options, so the test checks what the component asks to be drawn.
/// </summary>
/// <remarks>
/// The colours themselves are only seen on screen; this test proves that the in-range series gets
/// the green of the page, the out-of-range series gets the red, and that the limit lines use
/// neither of them.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
describe('MonitorChartComponent', () => {
  const green = '#118833';
  const red = '#cc2233';
  const grey = '#667788';
  const shade = 'rgba(10, 20, 30, 0.1)';
  const point = (time: number, value: number, ok: boolean): DisplayPoint => ({ time, value, ok });

  type MarkItem = { yAxis?: number; xAxis?: number };
  type Series = {
    name: string;
    lineStyle: { color: string; type?: string };
    data: unknown[];
    markLine?: { data: MarkItem[]; lineStyle: { color: string } };
    markArea?: { data: MarkItem[][]; itemStyle: { color: string }; label: { show: boolean } };
  };

  /// <summary>Makes the chart with the given inputs and returns the options of the last drawing.</summary>
  /// <returns>The options that were given to the fake chart.</returns>
  /// <param name="inputs">The component inputs to set, besides the unit, the title and the time range.</param>
  /// <Exceptions>None.</Exceptions>
  async function render(inputs: Record<string, unknown>): Promise<{ series: Series[]; xAxis: { type: string }; yAxis: { name: string } }> {
    const fixture = TestBed.createComponent(MonitorChartComponent);
    fixture.componentRef.setInput('title', 'Temperature');
    fixture.componentRef.setInput('unit', '°C');
    fixture.componentRef.setInput('from', 0);
    fixture.componentRef.setInput('to', 10_000);
    for (const [name, value] of Object.entries(inputs)) {
      fixture.componentRef.setInput(name, value);
    }
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return drawn[drawn.length - 1] as never;
  }

  beforeEach(() => {
    drawn.length = 0;
    document.documentElement.style.setProperty('--ok', green);
    document.documentElement.style.setProperty('--bad', red);
    document.documentElement.style.setProperty('--muted', grey);
    document.documentElement.style.setProperty('--simulation-shade', shade);
    vi.stubGlobal('ResizeObserver', class { observe = () => undefined; disconnect = () => undefined; });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    document.documentElement.style.removeProperty('--simulation-shade');
    document.documentElement.style.removeProperty('--ok');
    document.documentElement.style.removeProperty('--bad');
    document.documentElement.style.removeProperty('--muted');
  });

  it('draws a time axis, a labelled value axis and a green and a red line', async () => {
    const option = await render({ points: [point(1000, 25, true), point(2000, 60, false)], low: 15, high: 50 });

    expect(option.xAxis.type).toBe('time');
    expect(option.yAxis.name).toBe('°C');
    const [inRange, outOfRange] = option.series;
    expect(inRange.name).toBe('In range');
    expect(inRange.lineStyle.color).toBe(green);
    expect(outOfRange.name).toBe('Out of range');
    expect(outOfRange.lineStyle.color).toBe(red);
  });

  it('puts the points flagged in range on the green line and the point flagged out of range on the red line', async () => {
    const option = await render({ points: [point(1000, 25, true), point(2000, 26, true), point(3000, 60, false)] });
    const [inRange, outOfRange] = option.series;
    const valuesOf = (s: Series) => (s.data as [number, number | null][]).map((d) => d[1]);

    expect(valuesOf(inRange)).toEqual([25, 26, null]);
    expect(valuesOf(outOfRange)).toEqual([null, 26, 60]);
  });

  it('draws the two threshold lines in a neutral colour, never green or red', async () => {
    const option = await render({ points: [point(1000, 25, true)], low: 15, high: 50 });
    const limits = option.series.find((s) => s.name === 'Limits');

    expect(limits?.markLine?.data.map((d) => d.yAxis)).toEqual([15, 50]);
    expect(limits?.markLine?.lineStyle.color).toBe(grey);
    expect(limits?.markLine?.lineStyle.color).not.toBe(green);
    expect(limits?.markLine?.lineStyle.color).not.toBe(red);
  });

  it('shades each simulation area from its start to its end, with a neutral colour and no text', async () => {
    const option = await render({
      points: [point(1000, 25, true)],
      low: 15,
      high: 50,
      modeAreas: [{ from: 2000, to: 6000 }, { from: 8000, to: 9000 }],
    });
    const limits = option.series.find((s) => s.name === 'Limits');

    expect(limits?.markArea?.data.map((pair) => pair.map((d) => d.xAxis))).toEqual([[2000, 6000], [8000, 9000]]);
    expect(limits?.markArea?.itemStyle.color).toBe(shade);
    expect(limits?.markArea?.itemStyle.color).not.toBe(green);
    expect(limits?.markArea?.itemStyle.color).not.toBe(red);
    expect(limits?.markArea?.label.show).toBe(false);
  });

  it('draws no vertical simulation lines any more: the threshold lines are the only lines', async () => {
    const option = await render({ points: [point(1000, 25, true)], low: 15, high: 50, modeAreas: [{ from: 2000, to: 6000 }] });
    const data = option.series.find((s) => s.name === 'Limits')?.markLine?.data ?? [];

    expect(data.map((d) => d.xAxis)).toEqual([undefined, undefined]);
    expect(data.map((d) => d.yAxis)).toEqual([15, 50]);
  });

  it('shades the simulation area also when the limits are drawn as steps, and draws no area without a simulation', async () => {
    const steps = [{ time: 0, low: 15, high: 50 }];
    const shaded = await render({ points: [point(1000, 25, true)], limitSteps: steps, modeAreas: [{ from: 2000, to: 6000 }] });
    const plain = await render({ points: [point(1000, 25, true)], limitSteps: steps });

    expect(shaded.series.find((s) => s.name === 'Limits')?.markArea?.data).toHaveLength(1);
    expect(plain.series.find((s) => s.name === 'Limits')?.markArea?.data).toEqual([]);
  });

  it('draws limits that changed inside the range as two dashed step lines instead of two plain lines', async () => {
    const option = await render({
      points: [point(1000, 25, true)],
      limitSteps: [{ time: 0, low: 15, high: 50 }, { time: 5000, low: 20, high: 45 }],
    });
    const names = option.series.map((s) => s.name);
    const limits = option.series.find((s) => s.name === 'Limits');

    expect(names).toContain('Low limit');
    expect(names).toContain('High limit');
    expect(limits?.markLine?.data).toEqual([]);
    expect(option.series.find((s) => s.name === 'High limit')?.lineStyle.type).toBe('dashed');
  });

  it('draws without error when there are no points yet', async () => {
    const option = await render({ points: [] });

    expect(option.series.map((s) => s.name)).toEqual(['In range', 'Out of range', 'Limits']);
  });
});
