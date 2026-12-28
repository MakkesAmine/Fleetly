import { ChangeDetectionStrategy, Component, inject, input, model } from '@angular/core';
import { Format } from '../core/format';
import { I18n } from '../core/i18n';

/** The dial of the dashboard: eight steps from empty to full. */
@Component({
  selector: 'fl-fuel-gauge',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <svg viewBox="0 0 170 92" aria-hidden="true">
      <path class="back" d="M17 82A68 68 0 0 1 153 82" />
      <path
        class="level"
        d="M17 82A68 68 0 0 1 153 82"
        pathLength="100"
        [style.stroke-dasharray]="(eighths() ? eighths() * 12.5 : 0.01) + ' 100'"
      />
      <path
        class="needle"
        d="M85 82L80 78L85 28L90 78Z"
        [style.transform]="'rotate(' + (eighths() * 22.5 - 90) + 'deg)'"
      />
      <circle cx="85" cy="82" r="8" fill="#0b3b46" />
    </svg>
    <label>
      {{ electric() ? t('Batterie', 'Battery') : t('Carburant', 'Fuel') }}{{ t(' :', ':') }}
      <output>{{ format.fuel(eighths()) }}</output>
      <input
        type="range"
        min="0"
        max="8"
        [value]="eighths()"
        #range
        (input)="eighths.set(+range.value)"
        [attr.aria-valuetext]="format.fuel(eighths())"
      />
    </label>
  `,
  styles: `
    :host {
      display: grid;
      grid-template-columns: 170px minmax(0, 1fr);
      gap: 20px;
      align-items: end;
    }
    label {
      font-size: 15px;
      font-weight: 600;
    }
    .back,
    .level {
      fill: none;
      stroke: var(--fl-line);
      stroke-width: 12;
      stroke-linecap: round;
    }
    .level {
      stroke: var(--fl-azure);
      transition: stroke-dasharray 0.5s;
    }
    .needle {
      fill: var(--fl-petrol);
      transform-origin: 85px 82px;
      transition: transform 0.5s var(--fl-glide);
    }
    @media (max-width: 480px) {
      :host {
        grid-template-columns: 1fr;
      }
      svg {
        max-width: 170px;
      }
    }
  `,
})
export class FuelGauge {
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  readonly eighths = model.required<number>();
  readonly electric = input(false);
}
