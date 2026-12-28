import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { I18n } from '../core/i18n';

const STATE_NAMES = {
  booked: ['Réservée', 'Booked'],
  out: ['Chez le client', 'With the customer'],
  returned: ['Rendue', 'Returned'],
  workshop: ["À l'atelier", 'In the workshop'],
  breakdown: ['En panne', 'Broken down'],
} as const;

export type BookingState = keyof typeof STATE_NAMES;

/** One stay of a car in the calendar. Every state has its own pattern, never its colour alone. */
@Component({
  selector: 'fl-booking-bar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[attr.data-state]': 'state()' },
  template: `<span class="label"
    ><span class="fl-visually-hidden">{{ stateName() }}, </span><ng-content
  /></span>`,
  styles: `
    :host {
      display: flex;
      align-items: center;
      height: 42px;
      padding: 0 14px;
      border-radius: 21px;
      font: 620 14px/1.15 var(--fl-text);
      color: var(--fl-petrol);
    }
    .label {
      position: relative;
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    :host([data-state='booked']) {
      background: var(--fl-azure);
      color: #06303a;
    }
    :host([data-state='out']) {
      padding-right: 34px;
      color: var(--fl-white);
      background:
        radial-gradient(circle at calc(100% - 20px) 50%, var(--fl-white) 0 6px, transparent 6.7px),
        var(--fl-petrol);
    }
    :host([data-state='returned']) {
      background: #dde8eb;
      color: var(--fl-grey);
    }
    :host([data-state='workshop']) {
      background: repeating-linear-gradient(-45deg, #b4c4ca 0 7px, #dce6e9 7px 14px);
    }
    :host([data-state='breakdown']) {
      background: repeating-linear-gradient(-45deg, var(--fl-stop) 0 9px, var(--fl-white) 9px 18px);
      box-shadow: inset 0 0 0 2px var(--fl-stop);
      color: var(--fl-stop);
    }
    :host([data-state='workshop']) .label,
    :host([data-state='breakdown']) .label {
      padding: 3px 10px;
      border-radius: 999px;
      background: var(--fl-white);
      font-weight: 680;
    }
  `,
})
export class BookingBar {
  readonly state = input.required<BookingState>();
  private readonly t = inject(I18n).t;
  protected readonly stateName = computed(() => {
    const [fr, en] = STATE_NAMES[this.state()];
    return this.t(fr, en);
  });
}
