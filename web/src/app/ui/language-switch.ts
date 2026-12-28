import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { I18n } from '../core/i18n';

@Component({
  selector: 'fl-language-switch',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<button type="button" [attr.lang]="other()" (click)="i18n.lang.set(other())">
    {{ other() === 'en' ? 'English' : 'Français' }}
  </button>`,
  styles: `
    button {
      padding: 8px 0;
      border: 0;
      background: none;
      color: inherit;
      font: inherit;
      font-weight: 600;
      cursor: pointer;
    }
    button:hover {
      text-decoration: underline;
      text-underline-offset: 4px;
    }
  `,
})
export class LanguageSwitch {
  protected readonly i18n = inject(I18n);
  protected readonly other = () => (this.i18n.lang() === 'fr' ? 'en' : 'fr');
}
