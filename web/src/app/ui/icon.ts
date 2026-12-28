import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

// Drawn on a grid of 24, with one round pen.
const PATHS = {
  today:
    'M12 3v2M12 19v2M3 12h2M19 12h2M5.6 5.6 7 7M17 17l1.4 1.4M5.6 18.4 7 17M17 7l1.4-1.4M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8',
  planning:
    'M4 7a2 2 0 0 1 2-2h12a2 2 0 0 1 2 2v11a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2zM4 10h16M8 3v4M16 3v4M8 14h5M11 17h5',
  car: 'M4 16v-3.4L6.3 7.4A2.3 2.3 0 0 1 8.4 6h7.2a2.3 2.3 0 0 1 2.1 1.4l2.3 5.2V16M4 12.6h16M4 16h16v2.5h-3V16M4 16v2.5h3V16M7.4 14.3h.6M16 14.3h.6',
  person: 'M12 4a4 4 0 1 0 0 8 4 4 0 0 0 0-8M4.5 20c.8-3.6 3.8-5.5 7.5-5.5s6.7 1.9 7.5 5.5',
  money: 'M4 20V10M10 20V4M16 20v-7M21 20H3',
  agency: 'M4 20V9.5L12 4l8 5.5V20M4 20h16M9.5 20v-6h5v6',
  bell: 'M6.5 10a5.5 5.5 0 0 1 11 0c0 5 2 6 2 6h-15s2-1 2-6M10 19.5a2.2 2.2 0 0 0 4 0',
  store:
    'M4 9l1.5-5h13L20 9M4 9a2.7 2.7 0 0 0 5.3 0 2.7 2.7 0 0 0 5.4 0A2.7 2.7 0 0 0 20 9M5.5 12.5V20h13v-7.5M10 20v-4.5h4V20',
  globe: 'M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18M3 12h18M12 3c5 5 5 13 0 18M12 3c-5 5-5 13 0 18',
  leave:
    'M14 4H6.5A1.5 1.5 0 0 0 5 5.5v13A1.5 1.5 0 0 0 6.5 20H14M10 12h10M16.5 8.5 20 12l-3.5 3.5',
  plus: 'M12 5v14M5 12h14',
  close: 'M6 6l12 12M18 6 6 18',
  down: 'm6 9.5 6 6 6-6',
  up: 'm6 14.5 6-6 6 6',
  right: 'm9.5 6 6 6-6 6',
  check: 'm5 12.5 4.5 4.5L19 7.5',
  clock: 'M12 3.5a8.5 8.5 0 1 0 0 17 8.5 8.5 0 0 0 0-17M12 7.5V12l3 2',
  meter: 'M4.2 17a9 9 0 1 1 15.6 0M12 13.5l3.5-4.5M12 12.3a1.5 1.5 0 1 0 0 3 1.5 1.5 0 0 0 0-3',
  wrench:
    'M14.5 6.5a4.2 4.2 0 0 1 5-2.2l-2.7 2.7 1.7 2.5 2.3-1.7a4.2 4.2 0 0 1-5.8 3.9L8.5 18.2a2 2 0 1 1-2.9-2.9l6.6-6.4c.6-.6 1.3-1.5 2.3-2.4',
  paper: 'M7 3.5h7L18.5 8v12.5H7zM14 3.5V8h4.5M10 12h5.5M10 15.5h5.5',
  pin: 'M12 21s7-6.2 7-11.5a7 7 0 0 0-14 0C5 14.8 12 21 12 21M12 7a2.5 2.5 0 1 0 0 5 2.5 2.5 0 0 0 0-5',
  mail: 'M4 6h16v12H4zM4 7l8 6 8-6',
  chat: 'M12 4c5 0 8.5 3 8.5 7s-3.5 7-8.5 7c-1.2 0-2.3-.2-3.3-.5L4 19.5l1.3-3.7A6.5 6.5 0 0 1 3.5 11C3.5 7 7 4 12 4',
  copy: 'M9 9h11v11H9zM15 9V4H4v11h5',
  print: 'M7 8V3.5h10V8M7 17H4V8h16v9h-3M7 14h10v6.5H7z',
  camera: 'M4 8h3.5L9 5.5h6L16.5 8H20v11H4zM12 10a3.3 3.3 0 1 0 0 6.6A3.3 3.3 0 0 0 12 10',
  bin: 'M5 7h14M9.5 7V4h5v3M7 7l1 13h8l1-13M10.5 11v5.5M13.5 11v5.5',
  pen: 'm5 15-1 5 5-1L19.5 8.5l-4-4zM13 7l4 4',
  shield: 'M12 3.5 5 6v5.5c0 4.5 3 7.5 7 9 4-1.5 7-4.5 7-9V6zM9 12l2.2 2.2L15.2 10',
  seat: 'M8 4.5 9.5 14H16M8.5 17.5H17M9.5 14l-1.3 3.5M8 4.5a1.5 1.5 0 1 1 0-.1M17 17.5V20M9 17.5V20',
  gearbox: 'M6 5v14M12 5v14M18 5v7H6M6 5h.1M12 5h.1M18 5h.1M6 19h.1M12 19h.1',
  fuel: 'M5 20V5.5A1.5 1.5 0 0 1 6.5 4h6A1.5 1.5 0 0 1 14 5.5V20M4 20h11M5 11h9M14 8l3.5 2.5V17a1.5 1.5 0 0 0 3 0V9.5L17.5 6.5',
  phone:
    'M6 4h3.5l1.5 4.5-2 1.5a11 11 0 0 0 5 5l1.5-2 4.5 1.5V18a2 2 0 0 1-2 2C11 20 4 13 4 6a2 2 0 0 1 2-2',
  search: 'M10.5 4.5a6 6 0 1 0 0 12 6 6 0 0 0 0-12M15 15l5 5',
  more: 'M5 11.4a.6.6 0 1 0 0 1.2.6.6 0 0 0 0-1.2M12 11.4a.6.6 0 1 0 0 1.2.6.6 0 0 0 0-1.2M19 11.4a.6.6 0 1 0 0 1.2.6.6 0 0 0 0-1.2',
  key: 'M8 10.5a4 4 0 1 0 0 8 4 4 0 0 0 0-8M11 12l8.5-8.5M16 7l3 3M13.5 9.5l2 2',
  calendarPlus:
    'M4 7a2 2 0 0 1 2-2h12a2 2 0 0 1 2 2v11a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2zM4 10h16M8 3v4M16 3v4M12 12.5v5M9.5 15h5',
} as const;

export type IconName = keyof typeof PATHS;

/** Decoration only: its meaning is always written next to it, or on the button that holds it. */
@Component({
  selector: 'fl-icon',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<svg viewBox="0 0 24 24" aria-hidden="true"><path [attr.d]="path()" /></svg>`,
  styles: `
    :host {
      display: inline-block;
      flex: none;
      width: 1.35em;
      height: 1.35em;
      line-height: 0;
    }
    svg {
      width: 100%;
      height: 100%;
      fill: none;
      stroke: currentcolor;
      stroke-width: 1.9;
      stroke-linecap: round;
      stroke-linejoin: round;
    }
  `,
})
export class Icon {
  readonly name = input.required<IconName>();
  protected readonly path = computed(() => PATHS[this.name()]);
}
