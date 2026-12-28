import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import type { MaintenanceDue } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';

/** How far the next maintenance is, in kilometres and in days. */
@Component({
  selector: 'fl-due',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="fl-state" [attr.data-state]="due().level">{{ words() }}</span>`,
  styles: `
    .fl-state {
      align-items: baseline;
      white-space: normal;
    }
  `,
})
export class Due {
  private readonly i18n = inject(I18n);
  private readonly format = inject(Format);
  readonly due = input.required<MaintenanceDue>();
  protected readonly words = computed(() => {
    const { remainingKm: km, remainingDays: days } = this.due();
    const t = this.i18n.t;
    const parts = [
      km === null
        ? ''
        : km < 0
          ? `${this.format.km(-km)} ${t('de trop', 'over')}`
          : `${t('dans', 'in')} ${this.format.km(km)}`,
      days === null
        ? ''
        : days < 0
          ? `${this.day(-days)} ${t('de retard', 'late')}`
          : `${t('dans', 'in')} ${this.day(days)}`,
    ].filter(Boolean);
    return parts.join(t(' ou ', ' or '));
  });

  private day = (days: number) =>
    days > 62
      ? this.i18n.count(Math.round(days / 30.4), ['mois', 'mois'], ['month', 'months'])
      : this.i18n.count(days, ['jour', 'jours'], ['day', 'days']);
}
