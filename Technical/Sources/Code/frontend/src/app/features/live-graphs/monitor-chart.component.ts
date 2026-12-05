import { LineChart } from 'echarts/charts';
import { DataZoomInsideComponent, GridComponent, MarkAreaComponent, MarkLineComponent, TooltipComponent } from 'echarts/components';
import * as echarts from 'echarts/core';
import { CanvasRenderer } from 'echarts/renderers';
import { ChangeDetectionStrategy, Component, ElementRef, OnDestroy, afterNextRender, effect, input, output, viewChild } from '@angular/core';
import { LimitStep } from '../../core/archive-points';
import { DisplayPoint } from '../../core/decimate';
import { ModeArea } from '../../core/mode-areas';
import { splitByFlag } from '../../core/split-series'; // the class that splits points into two data series
import { ViewRange, inRightEdgeZone, timeAtPixel } from '../../core/zoom';

echarts.use([LineChart, GridComponent, TooltipComponent, MarkLineComponent, MarkAreaComponent, DataZoomInsideComponent, CanvasRenderer]);

/** How strongly the wheel zooms: the zoom factor is exp(delta * sensitivity), about 1.22 per mouse notch. */
const wheelSensitivity = 0.002; // two turns is one second?
/** The largest wheel delta that counts in one animation frame, so a huge jump cannot zoom to the limit at once. */
const wheelMaximum = 600;

/** The space left of the plot (the axis labels) and right of the plot, in pixels. */
const gridLeft = 58;
const gridRight = 24;
/** The last part of the plot width that counts as the right edge, where the wheel stays live. */
const rightEdgeFraction = 0.1;

/** A zoom asked for with the mouse wheel. */
export interface ZoomRequest {
  /** The time under the cursor, in milliseconds since 1970; it stays in place while zooming around it. */
  anchorMs: number;
  /** True when the cursor is at the right edge of the graph (where the newest data is). */
  atRightEdge: boolean;
  /** Below 1 zooms in, above 1 zooms out. */
  factor: number;
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// One time graph: time on X, a quantity on Y, green where the value was in range and red where
/// it was out of range, with the two threshold lines (FR-GRF-01, FR-GRF-02, FR-GRF-04).
/// </summary>
/// <remarks>
/// The colour of each part of the line comes from the in-range flag on each point, which the
/// backend decided; this component never compares a value with a limit. The points are split into
/// a green series and a red series (ECharts cannot colour a line by a flag), and each segment
/// takes the colour of its end point. Threshold lines are drawn
/// (as two plain dashed lines, or as dashed steps when the limits of the time of storing changed
/// inside the archive range) in a neutral colour because green and red are reserved for in range and out of range. Dragging
/// pans the time axis and reports the new range through viewChange. The mouse wheel is handled
/// here, not by ECharts (which cannot zoom out past the range it shows): a turn up or down is
/// reported through zoomRequest with a symmetric factor, the time under the cursor and whether the cursor is at the right edge, anywhere in the box, and the
/// page does not scroll over a graph. The parent reduces the data again for the new range, which
/// gives finer time detail when zoomed in (FR-GRF-06). Hovering shows the exact value and time (FR-GRF-07). The chart resizes with its
/// box and is released when the component is destroyed. The time ranges of the simulation are shaded with a slightly
/// darker neutral area behind the line (never green or red), without any text; the page explains the shade in a footer line.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-monitor-chart',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<div #host class="chart" role="img" [attr.aria-label]="title() + ' over time'"></div>`,
  styles: `
    :host {
      display: block;
      position: relative;
      height: 100%;
      min-height: 0;
    }
    .chart {
      position: absolute;
      inset: 0;
    }
  `,
})
export class MonitorChartComponent implements OnDestroy {
  readonly title = input.required<string>();
  readonly unit = input.required<string>();
  readonly points = input.required<DisplayPoint[]>(); // the input points
  readonly low = input<number | null>(null);
  readonly high = input<number | null>(null);
  /** The limits as steps, for the case that they changed inside the range; when given, they are drawn instead of low and high. */
  readonly limitSteps = input<LimitStep[] | null>(null);
  readonly from = input.required<number>();
  readonly to = input.required<number>();
  /** The time ranges of the simulation inside the range; each is drawn as a slightly darker area. */
  readonly modeAreas = input<readonly ModeArea[]>([]);
  /** True when the tooltip also shows the date (the archive covers days, the live graphs hours). */
  readonly showDate = input(false);
  /** The range after the user dragged (panned) the graph. */
  readonly viewChange = output<ViewRange>();
  /** A mouse wheel turn: the time under the cursor and the zoom factor (below 1 in, above 1 out). */
  readonly zoomRequest = output<ZoomRequest>();

  private readonly host = viewChild.required<ElementRef<HTMLDivElement>>('host');
  private chart: echarts.ECharts | null = null;
  private observer: ResizeObserver | null = null;
  private ignoreZoomUntil = 0;
  private zoomTimer: ReturnType<typeof setTimeout> | null = null;
  private wheelDelta = 0;
  private wheelX = 0;
  private wheelY = 0;
  private wheelFrame: number | null = null;
  private readonly onWheel = (event: WheelEvent): void => this.handleWheel(event);

  /// <summary>
  /// Creates the component. The chart is made after the first render and redrawn whenever an
  /// input changes.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  constructor() {
    afterNextRender(() => this.createChart());
    effect(() => {
      // Reading the inputs makes the effect run again when any of them changes.
      this.title();
      this.unit();
      this.points();
      this.low();
      this.high();
      this.limitSteps();
      this.modeAreas();
      this.from();
      this.to();
      this.showDate();
      this.draw();
    });
  }

  /// <summary>
  /// Releases the chart and the size observer.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  ngOnDestroy(): void {
    if (this.zoomTimer !== null) {
      clearTimeout(this.zoomTimer);
    }
    if (this.wheelFrame !== null) {
      cancelAnimationFrame(this.wheelFrame);
    }
    this.host().nativeElement.removeEventListener('wheel', this.onWheel, { capture: true }); // releases the wheel listener
    this.observer?.disconnect();
    this.chart?.dispose(); // releases the instance of the echart created in line 199
    this.chart = null;
  }

  /// <summary>
  /// Takes a wheel event: stops the page from scrolling and collects the turn. All events of one
  /// animation frame are added up and reported once, so a fast wheel or a track pad gives smooth
  /// zooming without redrawing for every event.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="event">The wheel event over the graph.</param>
  /// <Exceptions>None.</Exceptions>
  /// <remarks>
  /// Scrolling up (negative delta) zooms in and scrolling down zooms out; both use the same
  /// exponential step, so one turn up and one turn down undo each other.
  /// </remarks>
  private handleWheel(event: WheelEvent): void {
    event.preventDefault();
    const lineHeight = 16;
    const pageHeight = 400;
    const unit = event.deltaMode === 1 ? lineHeight : event.deltaMode === 2 ? pageHeight : 1;
    const rect = this.host().nativeElement.getBoundingClientRect();
    this.wheelDelta += event.deltaY * unit;
    this.wheelX = event.clientX - rect.left;
    this.wheelY = event.clientY - rect.top;
    if (this.wheelFrame === null) {
      this.wheelFrame = requestAnimationFrame(() => this.flushWheel());
    }
  }

  /// <summary>
  /// Reports the collected wheel turn as a zoom request, with whether the cursor is at the right edge.
  /// </summary>
  /// <returns>Nothing. Does nothing when the turn added up to zero or the chart is gone.</returns>
  /// <Exceptions>None.</Exceptions>
  private flushWheel(): void {
    this.wheelFrame = null;
    const delta = this.wheelDelta;
    this.wheelDelta = 0;
    if (this.chart === null || delta === 0) {
      return;
    }
    // Works from the pixel position alone, so a turn counts anywhere in the box (plot, axis
    // labels and margins), not only over the plot area.
    const width = this.host().nativeElement.clientWidth;
    const atRightEdge = inRightEdgeZone(this.wheelX, width, gridLeft, gridRight, rightEdgeFraction);
    const anchorMs = timeAtPixel(this.wheelX, width, gridLeft, gridRight, { from: this.from(), to: this.to() });
    const factor = Math.exp(Math.max(-wheelMaximum, Math.min(wheelMaximum, delta)) * wheelSensitivity);
    this.zoomRequest.emit({ anchorMs, atRightEdge, factor });
  }

  /// <summary>
  /// Makes the ECharts instance, listens for zoom and pan, and follows the size of the box.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  private createChart(): void {
    const element = this.host().nativeElement;
    this.chart = echarts.init(element);
    this.chart.on('datazoom', () => this.onZoom());
    // Not passive, because preventDefault stops the page from scrolling over a graph. Listening in
    // the capture phase means the turn is seen before ECharts, which stops wheel events over the
    // plot area, so it counts anywhere in the box.
    element.addEventListener('wheel', this.onWheel, { passive: false, capture: true });
    // The resize is done in the next animation frame; resizing inside the observer callback makes
    // the browser report "ResizeObserver loop completed with undelivered notifications".
    this.observer = new ResizeObserver(() => requestAnimationFrame(() => this.chart?.resize()));
    this.observer.observe(element);
    this.draw();
  }

  /// <summary>
  /// Reads the range that the user zoomed or panned to and reports it, after a short pause so a
  /// wheel turn that fires many events gives one report.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  private onZoom(): void {
    if (Date.now() < this.ignoreZoomUntil) {
      return;
    }
    if (this.zoomTimer !== null) {
      clearTimeout(this.zoomTimer);
    }
    this.zoomTimer = setTimeout(() => {
      const zoom = (this.chart?.getOption() as { dataZoom?: { startValue?: number; endValue?: number }[] } | undefined)?.dataZoom?.[0];
      if (zoom?.startValue !== undefined && zoom.endValue !== undefined && zoom.endValue > zoom.startValue) {
        this.viewChange.emit({ from: Math.round(zoom.startValue), to: Math.round(zoom.endValue) });
      }
    }, 120);
  }

  /// <summary>
  /// Draws the line, the colours, the threshold lines and the axes from the current inputs.
  /// </summary>
  /// <returns>Nothing. Does nothing until the chart exists.</returns>
  /// <Exceptions>None.</Exceptions>
  private draw(): void {
    if (this.chart === null) {
      return;
    }
    const css = getComputedStyle(document.documentElement);
    const ok = css.getPropertyValue('--ok').trim() || '#1a7f37';
    const bad = css.getPropertyValue('--bad').trim() || '#cf222e';
    const muted = css.getPropertyValue('--muted').trim() || '#5b6673';
    const shade = css.getPropertyValue('--simulation-shade').trim() || 'rgba(20, 30, 45, 0.09)';
    const unit = this.unit();
    const low = this.low();
    const high = this.high();
    const steps = this.limitSteps() ?? [];
    const showDate = this.showDate();

    const values = this.points().map((p) => p.value).filter((v) => Number.isFinite(v));
    const lowest = Math.min(...values, ...(low === null ? [] : [low]), ...steps.map((s) => s.low));
    const highest = Math.max(...values, ...(high === null ? [] : [high]), ...steps.map((s) => s.high));
    const hasRange = Number.isFinite(lowest) && Number.isFinite(highest);
    const pad = hasRange ? (highest - lowest || 1) * 0.12 : 0;

    // colouring-the-graph
    const { inRange, outOfRange } = splitByFlag(this.points());

    // A limit is only a dashed line; it has no text, so the graph stays calm.
    const limitLine = (value: number | null) => (value === null ? [] : [{ yAxis: value, label: { show: false } }]);
    // The simulation periods are a slightly darker area from the start to the end of each, with no text.
    const areas = this.modeAreas().map((area) => [{ xAxis: area.from }, { xAxis: area.to }]);
    // Limits that changed inside the range are dashed steps that run on to the right edge of the graph.
    const stepLine = (name: string, pick: (s: LimitStep) => number): object => {
      const data: number[][] = steps.map((s) => [s.time, pick(s)]);
      const last = steps[steps.length - 1];
      if (last !== undefined && this.to() > last.time) {
        data.push([this.to(), pick(last)]);
      }
      return { type: 'line', name, step: 'end', silent: true, showSymbol: false, lineStyle: { type: 'dashed', color: muted, width: 1 }, itemStyle: { color: muted }, data };
    };

    this.ignoreZoomUntil = Date.now() + 250;
    this.chart.setOption(
      {
        animation: false,
        grid: { left: gridLeft, right: gridRight, top: 18, bottom: 32 },
        tooltip: {
          trigger: 'axis',
          formatter: (params: unknown) => {
            // The green and the red series each have a point at this time; show the one that holds the value.
            // The dashed limit lines are series too; they are never the value.
            const item = (params as { seriesName: string; data: [number, number | null, number] }[]).find(
              (p) => (p.seriesName === 'In range' || p.seriesName === 'Out of range') && p.data && p.data[1] !== null,
            );
            if (!item || item.data[1] === null) {
              return '';
            }
            const time = new Date(item.data[0]);
            const two = (n: number) => String(n).padStart(2, '0');
            const clock = `${two(time.getHours())}:${two(time.getMinutes())}:${two(time.getSeconds())}`;
            const when = showDate ? `${time.getFullYear()}-${two(time.getMonth() + 1)}-${two(time.getDate())} ${clock}` : clock;
            const state = item.data[2] === 1 ? `<span style="color:${ok}">in range</span>` : `<span style="color:${bad}">out of range</span>`;
            return `${when}<br/><strong>${item.data[1].toFixed(2)} ${unit}</strong> (${state})`;
          },
        },
        xAxis: { type: 'time', min: this.from(), max: this.to(), axisLabel: { color: muted }, splitLine: { show: false } },
        yAxis: {
          type: 'value',
          scale: true,
          min: hasRange ? lowest - pad : undefined,
          max: hasRange ? highest + pad : undefined,
          axisLabel: { color: muted, formatter: (v: number) => String(Number(v.toFixed(1))) },
          name: unit,
          nameTextStyle: { color: muted },
        },
        dataZoom: [{ type: 'inside', xAxisIndex: 0, filterMode: 'none', start: 0, end: 100, zoomOnMouseWheel: false, moveOnMouseMove: true, moveOnMouseWheel: false }],
        series: [
          //passes the green series to this.lineSeries('In range', inRange, ok).
          this.lineSeries('In range', inRange, ok),
          this.lineSeries('Out of range', outOfRange, bad),
          {
            // An empty series that only carries the two dashed threshold lines.
            type: 'line',
            name: 'Limits',
            silent: true,
            data: [],
            markLine: {
              silent: true,
              symbol: 'none',
              lineStyle: { type: 'dashed', color: muted, width: 1 },
              data: steps.length > 0 ? [] : [...limitLine(low), ...limitLine(high)],
            },
            markArea: { silent: true, itemStyle: { color: shade, borderWidth: 0 }, label: { show: false }, data: areas },
          },
          ...(steps.length > 0 ? [stepLine('Low limit', (s) => s.low), stepLine('High limit', (s) => s.high)] : []),
        ],
      },
      { notMerge: false, replaceMerge: ['series'] },
    );
  }

  /// <summary>
  /// Builds one line series in one colour.
  /// </summary>
  /// <returns>The ECharts series definition.</returns>
  /// <param name="name">The series name.</param>
  /// <param name="data">The points as [time, value, flag].</param>
  /// <param name="color">The line colour.</param>
  /// <Exceptions>None.</Exceptions>
  private lineSeries(name: string, data: (number | null)[][], color: string): object {
    
    //colours the echart line
    return { type: 'line', name, showSymbol: false, connectNulls: false, lineStyle: { width: 2, color }, itemStyle: { color }, data };
  }
}
