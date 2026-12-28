import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { I18n } from '../core/i18n';
import { pageTitle } from '../core/page-title';
import { Session } from '../core/session';
import { CodeForm } from './code-form';
import { Door } from './door';
import { goNext } from './next';
import { RegisterForm } from './register-form';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CodeForm, Door, RegisterForm, RouterLink],
  template: `
    <fl-door>
      @if (session.account()?.emailConfirmed === false) {
        <h1>{{ t('Confirmez votre adresse', 'Confirm your address') }}</h1>
        <fl-code-form (done)="go(next())" />
        <p>
          <button type="button" class="fl-link" (click)="go(next())">
            {{ t('Plus tard, avant de réserver', 'Later, before booking') }}
          </button>
        </p>
      } @else {
        <h1>{{ t('Créer un compte', 'Create an account') }}</h1>
        <p>
          {{
            t(
              'Il sert à réserver et à retrouver vos contrats et factures.',
              'It lets you book, and find your contracts and invoices.'
            )
          }}
        </p>
        <fl-register-form />
        <p>
          {{ t('Déjà un compte ?', 'Already have an account?') }}
          <a class="fl-link" routerLink="/sign-in" [queryParams]="{ next: next() }">{{
            t('Se connecter', 'Sign in')
          }}</a>
        </p>
      }
    </fl-door>
  `,
  styles: `
    h1 {
      font-size: clamp(32px, 3.4vw, 46px);
    }
  `,
})
export default class Register {
  protected readonly t = inject(I18n).t;
  protected readonly go = goNext();
  protected readonly session = inject(Session);
  readonly next = input<string>();

  constructor() {
    pageTitle(() => this.t('Créer un compte', 'Create an account'));
  }
}
