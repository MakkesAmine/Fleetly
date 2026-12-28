import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { I18n } from '../core/i18n';
import { pageTitle } from '../core/page-title';
import { Door } from './door';
import { goNext } from './next';
import { SignInForm } from './sign-in-form';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Door, RouterLink, SignInForm],
  template: `
    <fl-door>
      <h1>{{ t('Se connecter', 'Sign in') }}</h1>
      <fl-sign-in-form (done)="go(next())" />
      <p>
        {{ t('Pas encore de compte ?', 'No account yet?') }}
        <a class="fl-link" routerLink="/register" [queryParams]="{ next: next() }">{{
          t('Créer un compte', 'Create an account')
        }}</a>
      </p>
    </fl-door>
  `,
  styles: `
    h1 {
      font-size: clamp(32px, 3.4vw, 46px);
    }
  `,
})
export default class SignIn {
  protected readonly t = inject(I18n).t;
  protected readonly go = goNext();
  readonly next = input<string>();

  constructor() {
    pageTitle(() => this.t('Se connecter', 'Sign in'));
  }
}
