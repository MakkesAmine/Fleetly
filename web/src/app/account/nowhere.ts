import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { I18n } from '../core/i18n';
import { pageTitle } from '../core/page-title';
import { Door } from './door';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Door, RouterLink],
  template: `
    <fl-door>
      <h1>{{ t("Cette route n'existe pas", 'This road goes nowhere') }}</h1>
      <p>
        {{
          t(
            "La page a changé d'adresse, ou votre compte n'y a pas accès.",
            'The page has moved, or your account has no access to it.'
          )
        }}
      </p>
      <p>
        <a class="fl-link" routerLink="/">{{
          t("Revenir à l'accueil", 'Back to the home page')
        }}</a>
      </p>
    </fl-door>
  `,
  styles: `
    h1 {
      font-size: clamp(30px, 3.2vw, 44px);
    }
  `,
})
export default class Nowhere {
  protected readonly t = inject(I18n).t;

  constructor() {
    pageTitle(() => this.t('Page introuvable', 'Page not found'));
  }
}
