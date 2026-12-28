import {
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  input,
  linkedSignal,
  model,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { Format } from '../core/format';
import { I18n } from '../core/i18n';
import { addDays, Day, daysBetween } from '../core/zoned';

// Whole weeks, so that the road keeps its rhythm when it gets longer
const SCALES = [21, 35, 49, 70, 98];

/** How many days the road must show for a return on this day of the road: some room is always left after it. */
export const roadLength = (lastDay: number) =>
  SCALES.find((scale) => scale >= lastDay + 4) ?? SCALES.at(-1)!;

/** The first day shown: it moves only when the departure is far from it, or when the return would be out of sight. */
export function roadStart(today: Day, start: Day, from: Day, to: Day): Day {
  const at = daysBetween(start, from);
  if (at >= 0 && at <= 14 && daysBetween(start, to) < SCALES.at(-1)! - 3) return start;
  const wanted = addDays(from, -3);
  return wanted < today ? today : wanted;
}

/**
 * The days as a road. Two milestones, the departure and the return, are dragged or moved with the arrow keys.
 * It shows three weeks, and grows with the rental: three months stay on one screen.
 */
@Component({
  selector: 'fl-days-road',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button type="button" class="turn" [disabled]="start() <= today()" (click)="turn(-7)">
      <span aria-hidden="true">‹</span
      ><span class="fl-visually-hidden">{{ t('Une semaine plus tôt', 'One week earlier') }}</span>
    </button>
    <div class="road" #road>
      <div
        class="track"
        #track
        [class.dragging]="dragging()"
        [class.far]="length() > 35"
        [class.middle]="length() === 35"
        [style.grid-template-columns]="'repeat(' + length() + ', minmax(0, 1fr))'"
      >
        <div
          class="stretch"
          [style.left.%]="center(from())"
          [style.width.%]="center(to()) - center(from())"
        ></div>
        @for (day of days(); track day) {
          <button
            type="button"
            class="day"
            tabindex="-1"
            aria-hidden="true"
            [class.inside]="day >= from() && day <= to()"
            [disabled]="day < today()"
            (click)="pick(day)"
          >
            @if (length() <= 35) {
              {{ format.weekday(day) }}
            }
            @if (length() <= 35 || $index % 7 === 0) {
              <b>{{ format.dayNumber(day) }}</b>
            }
            @if (day.endsWith('-01') || ($first && (length() <= 35 || day.slice(8) < '22'))) {
              <i>{{ format.shortMonth(day) }}</i>
            }
          </button>
        }
        <button
          type="button"
          class="stone"
          role="slider"
          [style.left.%]="center(from())"
          [attr.aria-label]="t('Jour de départ', 'Departure day')"
          [attr.aria-valuemin]="0"
          [attr.aria-valuemax]="length() - 1"
          [attr.aria-valuenow]="index(from())"
          [attr.aria-valuetext]="format.longDay(from())"
          (pointerdown)="hold($event)"
          (pointermove)="drag($event, 'from')"
          (pointerup)="release()"
          (pointercancel)="release()"
          (keydown)="key($event, 'from')"
        >
          {{ t('Départ', 'Pick-up') }}
        </button>
        <button
          type="button"
          class="stone return"
          role="slider"
          [style.left.%]="center(to())"
          [attr.aria-label]="t('Jour de retour', 'Return day')"
          [attr.aria-valuemin]="0"
          [attr.aria-valuemax]="length() - 1"
          [attr.aria-valuenow]="index(to())"
          [attr.aria-valuetext]="format.longDay(to())"
          (pointerdown)="hold($event)"
          (pointermove)="drag($event, 'to')"
          (pointerup)="release()"
          (pointercancel)="release()"
          (keydown)="key($event, 'to')"
        >
          {{ t('Retour', 'Return') }}
        </button>
      </div>
    </div>
    <button
      type="button"
      class="turn"
      [disabled]="daysBetween(today(), start()) > 330"
      (click)="turn(7)"
    >
      <span aria-hidden="true">›</span
      ><span class="fl-visually-hidden">{{ t('Une semaine plus tard', 'One week later') }}</span>
    </button>
  `,
  styleUrl: './days-road.scss',
})
export class DaysRoad {
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  protected readonly daysBetween = daysBetween;

  readonly today = input.required<Day>();
  /** First day shown. */
  readonly start = model.required<Day>();
  readonly from = model.required<Day>();
  readonly to = model.required<Day>();
  /** The longest rental, in days. */
  readonly most = input(90);
  readonly settled = output<void>();

  protected readonly dragging = signal(false);
  // While a milestone is held, the road does not change under the hand.
  protected readonly length = linkedSignal<{ needed: number; held: boolean }, number>({
    source: () => ({ needed: roadLength(this.index(this.to())), held: this.dragging() }),
    computation: ({ needed, held }, previous) => (held && previous ? previous.value : needed),
  });
  protected readonly days = computed(() =>
    Array.from({ length: this.length() }, (_, i) => addDays(this.start(), i)),
  );
  private readonly track = viewChild.required<ElementRef<HTMLElement>>('track');

  protected readonly index = (day: Day) => daysBetween(this.start(), day);
  protected readonly center = (day: Day) => ((this.index(day) + 0.5) / this.length()) * 100;

  /** A tap moves the milestone that is closer. */
  protected pick(day: Day): void {
    const closer = Math.abs(daysBetween(day, this.from())) < Math.abs(daysBetween(day, this.to()));
    this.move(closer || day < this.from() ? 'from' : 'to', day);
  }

  protected turn(days: number): void {
    const start = addDays(this.start(), days);
    const next = start < this.today() ? this.today() : start;
    const shift = daysBetween(this.start(), next);
    this.start.set(next);
    // The milestones travel with the road: they never leave the screen.
    this.from.set(addDays(this.from(), shift));
    this.to.set(addDays(this.to(), shift));
  }

  protected hold(event: PointerEvent): void {
    (event.currentTarget as HTMLElement).setPointerCapture(event.pointerId);
    this.dragging.set(true);
  }

  protected drag(event: PointerEvent, which: 'from' | 'to'): void {
    if (!(event.currentTarget as HTMLElement).hasPointerCapture(event.pointerId)) return;
    const box = this.track().nativeElement.getBoundingClientRect();
    this.move(
      which,
      addDays(
        this.start(),
        Math.min(
          this.length() - 1,
          Math.max(0, Math.floor(((event.clientX - box.left) / box.width) * this.length())),
        ),
      ),
    );
  }

  protected release(): void {
    this.dragging.set(false);
    this.settled.emit();
  }

  protected key(event: KeyboardEvent, which: 'from' | 'to'): void {
    const step = {
      ArrowLeft: -1,
      ArrowDown: -1,
      ArrowRight: 1,
      ArrowUp: 1,
      PageUp: 7,
      PageDown: -7,
    }[event.key];
    if (!step) return;
    event.preventDefault();
    this.move(which, addDays(which === 'from' ? this.from() : this.to(), step));
    this.start.set(roadStart(this.today(), this.start(), this.from(), this.to()));
  }

  /** Moves one milestone. The other one follows only when the order or the longest rental asks for it. */
  move(which: 'from' | 'to', wanted: Day): void {
    const day = wanted < this.today() ? this.today() : wanted;
    if (which === 'from') {
      this.from.set(day);
      if (this.to() < day) this.to.set(day);
      if (daysBetween(day, this.to()) > this.most()) this.to.set(addDays(day, this.most()));
    } else {
      const last = addDays(this.from(), this.most());
      this.to.set(day > last ? last : day);
      if (this.from() > day) this.from.set(day);
    }
  }
}
