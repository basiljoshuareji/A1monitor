import { ChangeDetectionStrategy, Component, input } from '@angular/core';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The buzzer icon that appears while a value is outside its range (FR-ALM-05).
/// </summary>
/// <remarks>
/// It makes no sound: the requirement is a picture on the screen. When active it is red, because
/// red means out of range; when idle it is grey. The meaning is also in the text for screen
/// readers, so it does not depend on colour alone.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-buzzer-icon',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <svg viewBox="0 0 24 24" width="28" height="28" role="img" [class.active]="active()" [attr.aria-label]="active() ? 'Buzzer on: a value is out of range' : 'Buzzer off: all values are in range'">
      <title>{{ active() ? 'Buzzer on: a value is out of range' : 'Buzzer off: all values are in range' }}</title>
      <path d="M12 3a6 6 0 0 0-6 6v4l-2 3h16l-2-3V9a6 6 0 0 0-6-6z" fill="currentColor" />
      <path d="M10 19a2 2 0 0 0 4 0z" fill="currentColor" />
      @if (active()) {
        <path d="M3 8a9 9 0 0 1 3-5M21 8a9 9 0 0 0-3-5" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" />
      }
    </svg>
  `,
  styles: `
    svg {
      color: var(--muted);
      vertical-align: middle;
    }
    svg.active {
      color: var(--bad);
      animation: ring 0.9s ease-in-out infinite;
      transform-origin: 50% 10%;
    }
    @keyframes ring {
      0%,
      100% {
        transform: rotate(0);
      }
      25% {
        transform: rotate(8deg);
      }
      75% {
        transform: rotate(-8deg);
      }
    }
    @media (prefers-reduced-motion: reduce) {
      svg.active {
        animation: none;
      }
    }
  `,
})
export class BuzzerIconComponent {
  /** True while at least one value is out of range. */
  readonly active = input(false);
}
