import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { I18n } from '../core/i18n';

/** A Tunisian number plate: "000 TUN 0118". Every plate of the demo is fictitious (series 000). */
@Component({
  selector: 'fl-plate',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span role="img" [attr.aria-label]="name()">
    @if (parts(); as parts) {
      <bdi>{{ parts[1] }}</bdi><bdi lang="ar">تونس</bdi><bdi>{{ parts[2] }}</bdi>
    } @else {
      <bdi>{{ plate() }}</bdi>
    }
  </span>`,
  styles: `
    span {
      display: inline-flex;
      gap: 5px;
      direction: ltr;
      padding: 1px 6px;
      border-radius: 3px;
      background: #15191b;
      color: var(--fl-white);
      font-size: 12px;
      font-weight: 500;
      line-height: 1.35;
      font-variant-numeric: tabular-nums;
      white-space: nowrap;
    }
  `,
})
export class Plate {
  private readonly t = inject(I18n).t;
  readonly plate = input.required<string>();
  protected readonly parts = computed(() => /^(\d+)\D+(\d+)$/.exec(this.plate()));
  protected readonly name = computed(() => {
    const parts = this.parts();
    const word = this.t('Plaque', 'Plate');
    return parts
      ? `${word} ${parts[1]} ${this.t('Tunisie', 'Tunisia')} ${parts[2]}`
      : `${word} ${this.plate()}`;
  });
}
