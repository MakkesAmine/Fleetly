import { ChangeDetectionStrategy, Component, computed, inject, model } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { Format } from '../core/format';
import { I18n } from '../core/i18n';

/** One month at a time. The value is written 2027-01. */
@Component({
  selector: 'fl-month-turn',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton],
  template: `
    <button matButton="outlined" (click)="turn(-1)">{{ t('Mois avant', 'Month before') }}</button>
    <strong aria-live="polite">{{ format.month(month()) }}</strong>
    <button matButton="outlined" [disabled]="last()" (click)="turn(1)">
      {{ t('Mois après', 'Month after') }}
    </button>
  `,
  styles: `
    :host {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      align-items: center;
    }
    strong {
      min-width: 130px;
      text-align: center;
      text-transform: capitalize;
    }
  `,
})
export class MonthTurn {
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  readonly month = model.required<string>();
  protected readonly last = computed(() => this.month() >= this.format.today().slice(0, 7));

  protected turn(step: number): void {
    const [year, month] = this.month().split('-').map(Number);
    this.month.set(new Date(Date.UTC(year, month - 1 + step, 1)).toISOString().slice(0, 7));
  }
}
