import {
  booleanAttribute,
  ChangeDetectionStrategy,
  Component,
  computed,
  input,
} from '@angular/core';
import type { VehicleBody } from '../core/api.types';

interface Shape {
  body: string;
  windows: string[];
  wheels: [number, number];
  radius: number;
  front: [number, number];
  back: [number, number];
  doors: [number, number];
}

// Original outlines: no maker is copied.
const SHAPES: Record<VehicleBody, Shape> = {
  Hatch: {
    body: 'M26 68C22 68 19 65 19 60L20 44C20 37 24 33 30 30L52 13C57 9.5 63 8 71 8H112C125 8 134 11 143 18L163 34L190 38C205 40 213 46 214 56L215 62C215 66 212 68 208 68Z',
    windows: [
      'M48 32L64 18C67 15.5 70 14.5 75 14.5H92V32Z',
      'M98 14.5H112C122 14.5 129 17 136 22.5L148 32H98Z',
    ],
    wheels: [57, 177],
    radius: 16,
    front: [205, 46],
    back: [20, 40],
    doors: [95, 152],
  },
  Sedan: {
    body: 'M18 68C14 68 12 65 12 61L13 48C13 41 17 37 24 35.5L54 32L76 16C83 11 91 10 100 10H122C134 10 142 12 151 18L174 34L204 38C219 40 226 46 227 56L228 62C228 66 225 68 221 68Z',
    windows: [
      'M66 32L83 19.5C87 16.8 92 16 98 16H107V32Z',
      'M113 16H122C132 16 138 17.6 145 22.5L159 32H113Z',
    ],
    wheels: [54, 186],
    radius: 16,
    front: [217, 45],
    back: [13, 43],
    doors: [110, 164],
  },
  Suv: {
    body: 'M24 69C20 69 17 66 17 62V40C17 33 21 29 27 26L44 10C48 6 53 5 60 5H124C135 5 142 7.5 149 13L170 30L201 34C215 36 222 42 223 52L224 62C224 67 221 69 217 69Z',
    windows: [
      'M42 28L55 15C58 12.2 61 11.5 66 11.5H93V28Z',
      'M99 11.5H124C133 11.5 138 13 144 17.8L156 28H99Z',
    ],
    wheels: [58, 182],
    radius: 18.5,
    front: [213, 42],
    back: [17, 36],
    doors: [96, 160],
  },
  Mono: {
    body: 'M28 68C23 68 20 65 20 60L21 42C21 35 25 31 31 27L55 11C62 7 70 6 80 6H114C130 6 142 10 154 18L180 35L197 39C210 42 216 48 217 57V62C217 66 214 68 210 68Z',
    windows: [
      'M46 30L64 17C68 14 73 12.5 80 12.5H96V30Z',
      'M102 12.5H114C128 12.5 138 16 147 21.5L160 30H102Z',
    ],
    wheels: [58, 178],
    radius: 16.5,
    front: [207, 46],
    back: [20, 38],
    doors: [99, 164],
  },
  Van: {
    body: 'M20 69C16 69 14 66 14 62V14C14 8 17 5 23 5H150C160 5 166 7 172 14L188 33L212 39C222 42 226 47 226 55V62C226 67 223 69 219 69Z',
    windows: ['M140 11H150C158 11 162 12.5 166 17L178 32H140Z'],
    wheels: [56, 188],
    radius: 17,
    front: [216, 46],
    back: [14, 44],
    doors: [134, 182],
  },
};

/** A car seen from the side, in its real colour. Decoration only: its name is always written next to it. */
@Component({
  selector: 'fl-car',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.rolling]': 'rolling()', '[class.warning]': 'warning()' },
  template: `
    <svg viewBox="0 0 240 90" aria-hidden="true">
      <ellipse cx="121" cy="84" rx="106" ry="4.5" fill="#06222b" opacity=".2" />
      <path [attr.d]="shape().body" [attr.fill]="paint()" />
      <path [attr.d]="shape().body" fill="url(#fl-shade)" />
      <path [attr.d]="sill()" stroke="#0e2228" stroke-width="7" opacity=".32" />
      @for (window of shape().windows; track $index) {
        <path [attr.d]="window" fill="url(#fl-glass)" />
      }
      <path
        [attr.d]="doors()"
        stroke="#0e2228"
        stroke-opacity=".28"
        stroke-width="1.6"
        fill="none"
      />
      <path
        [attr.d]="handle()"
        stroke="#0e2228"
        stroke-opacity=".5"
        stroke-width="2.6"
        stroke-linecap="round"
      />
      <rect
        class="light"
        [attr.x]="shape().front[0] - 8"
        [attr.y]="shape().front[1]"
        width="15"
        height="6.5"
        rx="3"
        fill="#fff5d6"
        [attr.transform]="'rotate(12 ' + shape().front.join(' ') + ')'"
      />
      <rect
        class="light"
        [attr.x]="shape().back[0]"
        [attr.y]="shape().back[1]"
        width="6.5"
        height="11"
        rx="3"
        fill="#d8322b"
      />
      @for (x of shape().wheels; track x) {
        <circle
          [attr.cx]="x"
          cy="68"
          [attr.r]="shape().radius + 2.5"
          fill="#0e2228"
          opacity=".55"
        />
        <g class="wheel">
          <circle [attr.cx]="x" cy="68" [attr.r]="shape().radius" fill="#1b2629" />
          <circle [attr.cx]="x" cy="68" [attr.r]="shape().radius * 0.62" fill="#dce5e8" />
          @for (turn of [0, 72, 144, 216, 288]; track turn) {
            <path
              [attr.d]="'M' + x + ' 68V' + (68 - shape().radius * 0.58)"
              stroke="#7c8e95"
              stroke-width="3"
              [attr.transform]="'rotate(' + turn + ' ' + x + ' 68)'"
            />
          }
          <circle [attr.cx]="x" cy="68" [attr.r]="shape().radius * 0.17" fill="#55686f" />
        </g>
      }
    </svg>
  `,
  styles: `
    :host {
      display: block;
    }
    svg {
      display: block;
      width: 100%;
      height: auto;
      overflow: visible;
    }
    .wheel {
      transform-box: fill-box;
      transform-origin: center;
    }
    :host(.rolling) .wheel {
      animation: turn 0.7s linear infinite;
    }
    :host(.warning) .light {
      animation: warn 0.55s steps(2, jump-none) 8 alternate;
    }
    @keyframes turn {
      to {
        transform: rotate(360deg);
      }
    }
    @keyframes warn {
      from {
        fill: #ffb52e;
      }
      to {
        fill: #5b4a2a;
      }
    }
  `,
})
export class Car {
  readonly body = input.required<VehicleBody>();
  readonly paint = input.required<string>();
  readonly rolling = input(false, { transform: booleanAttribute });
  readonly warning = input(false, { transform: booleanAttribute });

  protected readonly shape = computed(() => SHAPES[this.body()]);
  protected readonly sill = computed(() => {
    const { wheels, radius } = this.shape();
    return `M${wheels[0] + radius} 64H${wheels[1] - radius}`;
  });
  protected readonly doors = computed(() => {
    const [first, second] = this.shape().doors;
    return `M${first} 34V58M${second} 36C${second + 4} 44 ${second + 3} 52 ${second - 3} 59`;
  });
  protected readonly handle = computed(() => `M${this.shape().doors[0] + 7} 40h12`);
}
