import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import type { VehicleBody } from '../core/api.types';
import { Car } from './car';
import { AGAVES, CLOUD, CLOUDS, HOUSES, LAMPS, PALMS, STARS } from './scenery';
import { skyAt } from './sky';

/** The road along the sea. The sky shows the chosen hour, the car stands above the chosen days. */
@Component({
  selector: 'fl-road-scene',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Car],
  host: {
    '[style.--sky-1]': 'sky().top',
    '[style.--sky-2]': 'sky().middle',
    '[style.--sky-3]': 'sky().horizon',
    '[style.--night]': 'sky().night',
    '[style.color]': 'sky().ink',
    '[style.--fl-focus]': 'sky().ink',
    '[style.--light]': "sky().sun.visible ? sky().sun.left + '%' : sky().moon.left + '%'",
    '(pointermove)': 'look($event)',
    '[class.away]': 'away()',
  },
  template: `
    <div class="back" aria-hidden="true">
      <svg class="stars" viewBox="0 0 1000 300" preserveAspectRatio="none">
        @for (star of stars; track $index) {
          <circle
            [attr.cx]="star.x"
            [attr.cy]="star.y"
            [attr.r]="star.r"
            [attr.opacity]="star.opacity"
            fill="#fff"
          />
        }
      </svg>
      <div
        class="sun"
        [style.left.%]="sky().sun.left"
        [style.top.%]="sky().sun.top"
        [class.gone]="!sky().sun.visible"
      ></div>
      <div
        class="moon"
        [style.left.%]="sky().moon.left"
        [style.top.%]="sky().moon.top"
        [class.gone]="!sky().moon.visible"
      ></div>
      <div class="strip clouds">
        @for (copy of [0, 1]; track copy) {
          <svg width="1700" viewBox="0 0 1700 190">
            @for (cloud of clouds; track $index) {
              <path
                [attr.d]="cloudShape"
                fill="#fff"
                [attr.transform]="
                  'translate(' + cloud.x + ' ' + cloud.y + ') scale(' + cloud.size + ')'
                "
              />
            }
          </svg>
        }
      </div>
      <div class="gulls">
        @for (gull of [0, 1, 2]; track gull) {
          <svg viewBox="0 0 40 16">
            <path d="M2 10Q11 0 20 9Q29 0 38 10" />
          </svg>
        }
      </div>
      <svg class="hills" viewBox="0 0 1440 200" preserveAspectRatio="xMidYMax slice">
        <path
          fill="#6fa9be"
          d="M640 200C720 176 790 150 850 112C888 88 908 48 938 38C962 31 976 70 1002 78C1028 85 1044 34 1078 26C1112 20 1132 78 1172 106C1226 146 1310 170 1440 184V200Z"
        />
        <path fill="#86b9cb" d="M0 200C120 176 260 168 420 178C560 186 640 192 760 200Z" />
      </svg>
      <div class="sea">
        <div class="glitter"></div>
        <div class="swell"></div>
        <div class="swell near"></div>
        <svg class="boat" viewBox="0 0 60 60">
          <path fill="#fff" d="M29 5v35H9Q24 27 29 5Z" />
          <path fill="#ffb996" d="M33 12Q46 26 50 40H33Z" />
          <path fill="#1f78b4" d="M5 44h50l-7 10H13Z" />
        </svg>
      </div>
      <div class="strip village">
        @for (copy of [0, 1]; track copy) {
          <svg width="1400" viewBox="0 0 1400 190">
            <path
              fill="#7fa08a"
              d="M0 190V128C150 96 300 92 470 112C640 132 760 104 930 98C1100 92 1260 116 1400 128V190Z"
            />
            @for (house of houses; track $index) {
              <path [attr.d]="house.wall" fill="#fbfefe" />
              <path [attr.d]="house.shade" fill="#d7e6eb" />
              @if (house.dome) {
                <path [attr.d]="house.dome" fill="#f1f8fa" />
              }
              <path [attr.d]="house.door" fill="#1f78b4" />
              @for (window of house.windows; track $index) {
                <rect
                  class="window"
                  [attr.x]="window.x"
                  [attr.y]="window.y"
                  width="8"
                  height="11"
                  rx="1"
                />
              }
            }
          </svg>
        }
      </div>
      <div class="dusk"></div>
      <div class="strip roadside">
        @for (copy of [0, 1]; track copy) {
          <svg width="1700" viewBox="0 0 1700 230">
            @for (palm of palms; track $index) {
              <path [attr.d]="palm.trunk" stroke="#4a5b4c" stroke-width="9" fill="none" />
              <g class="palm" [style.transform-origin]="palm.heart">
                @for (leaf of palm.leaves; track $index) {
                  <path [attr.d]="leaf" fill="#2f6b57" />
                }
              </g>
            }
            @for (leaf of agaves; track $index) {
              <path [attr.d]="leaf" fill="#4e8c76" />
            }
            @for (x of lamps; track x) {
              <path
                [attr.d]="'M' + x + ' 230V98q0-16 16-16h26'"
                stroke="#3c4c53"
                stroke-width="5"
                fill="none"
              />
              <rect class="lamp" [attr.x]="x + 34" y="79" width="24" height="7" rx="3" />
            }
          </svg>
        }
      </div>
      <div class="road"></div>
      <div class="oncoming"><fl-car body="Suv" paint="#e9eef0" rolling /></div>
    </div>
    <div class="driver" [style.left.%]="position()" aria-hidden="true">
      <div class="beam"></div>
      <div class="springs"><fl-car [body]="body()" [paint]="paint()" rolling /></div>
    </div>
    <ng-content />
  `,
  styleUrl: './road-scene.scss',
})
export class RoadScene {
  readonly hour = input(12);
  readonly position = input(30);
  readonly body = input<VehicleBody>('Hatch');
  readonly paint = input('#f0765e');

  private readonly shownHour = signal(12);
  protected readonly away = signal(false);
  protected readonly sky = computed(() => skyAt(this.shownHour()));
  protected readonly stars = STARS;
  protected readonly clouds = CLOUDS;
  protected readonly cloudShape = CLOUD;
  protected readonly houses = HOUSES;
  protected readonly palms = PALMS;
  protected readonly agaves = AGAVES;
  protected readonly lamps = LAMPS;

  private readonly calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private looking = 0;

  constructor() {
    let frame = 0;
    // The sky travels from one hour to the next instead of jumping.
    effect(() => {
      const [from, to] = [untracked(this.shownHour), this.hour()];
      cancelAnimationFrame(frame);
      if (this.calm) return this.shownHour.set(to);
      const start = performance.now();
      const step = (now: number) => {
        const part = Math.min(1, (now - start) / 600);
        this.shownHour.set(from + (to - from) * (1 - (1 - part) ** 3));
        if (part < 1) frame = requestAnimationFrame(step);
      };
      frame = requestAnimationFrame(step);
    });

    // Out of sight, nothing moves: no battery is spent for nobody.
    const destroyed = inject(DestroyRef);
    afterNextRender(() => {
      const observer = new IntersectionObserver(([entry]) => this.away.set(!entry.isIntersecting));
      observer.observe(this.host);
      destroyed.onDestroy(() => {
        observer.disconnect();
        cancelAnimationFrame(frame);
        cancelAnimationFrame(this.looking);
      });
    });
  }

  /** The landscape turns a little with the pointer: what is near moves more than what is far. */
  protected look(event: PointerEvent): void {
    if (this.calm || event.pointerType !== 'mouse') return;
    cancelAnimationFrame(this.looking);
    this.looking = requestAnimationFrame(() =>
      this.host.style.setProperty(
        '--look',
        String(Math.round((event.clientX / innerWidth - 0.5) * 200) / 100),
      ),
    );
  }
}
