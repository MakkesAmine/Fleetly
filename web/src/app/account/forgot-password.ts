import {
  ChangeDetectionStrategy,
  Component,
  inject,
  input,
  linkedSignal,
  signal,
} from '@angular/core';
import { email, form, FormField, FormRoot, required } from '@angular/forms/signals';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { explain } from '../core/errors';
import { I18n } from '../core/i18n';
import { pageTitle } from '../core/page-title';
import { Session } from '../core/session';
import { Field } from '../ui/field';
import { Door } from './door';

/** Asks for a link by e-mail. The answer is the same whether the address has an account or not. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Door, Field, FormField, FormRoot, MatButton, RouterLink],
  template: `
    <fl-door>
      <h1>{{ t('Mot de passe oublié', 'Forgotten password') }}</h1>
      @if (sent(); as address) {
        <p role="status">
          {{ t('Si un compte existe avec', 'If an account exists with') }}
          <strong>{{ address }}</strong>,
          {{
            t(
              'un lien vient de partir. Il est valable une heure et ne sert qu’une fois. Regardez aussi dans les courriers indésirables.',
              'a link has just been sent. It is valid for one hour and works once. Look in the junk mail as well.'
            )
          }}
        </p>
        <button type="button" class="fl-link" (click)="sent.set('')">
          {{ t('Changer d’adresse', 'Change the address') }}
        </button>
      } @else {
        <p>
          {{
            t(
              'Écrivez l’adresse de votre compte. Vous recevrez un lien pour choisir un autre mot de passe.',
              'Type the address of your account. You will receive a link to choose another password.'
            )
          }}
        </p>
        <form [formRoot]="entry">
          <fl-field [label]="t('Adresse e-mail', 'Email address')" [of]="entry.email">
            <input
              class="fl-input"
              type="email"
              autocomplete="username"
              [formField]="entry.email"
            />
          </fl-field>
          @if (failure()) {
            <p class="fl-error" role="alert">{{ failure() }}</p>
          }
          <button matButton="filled" type="submit" [disabled]="entry().submitting()">
            {{ t('Recevoir le lien', 'Get the link') }}
          </button>
        </form>
      }
      <p>
        <a class="fl-link" routerLink="/sign-in">{{ t('Se connecter', 'Sign in') }}</a>
      </p>
    </fl-door>
  `,
  styles: `
    h1 {
      font-size: clamp(30px, 3.2vw, 44px);
    }
    form {
      display: grid;
      gap: 6px;
    }
    button {
      justify-self: start;
    }
  `,
})
export default class ForgotPassword {
  private readonly i18n = inject(I18n);
  private readonly session = inject(Session);
  protected readonly t = this.i18n.t;
  /** The address already typed on the page before. */
  readonly email = input('');
  protected readonly sent = signal('');
  protected readonly failure = signal('');

  protected readonly entry = form(
    linkedSignal(() => ({ email: this.email() ?? '' })),
    (path) => {
      required(path.email);
      email(path.email);
    },
    {
      submission: {
        action: async (field) => {
          this.failure.set('');
          const address = field().value().email.trim();
          try {
            await this.session.forgot(address);
            this.sent.set(address);
          } catch (error) {
            this.failure.set(explain(error, this.i18n));
          }
        },
      },
    },
  );

  constructor() {
    pageTitle(() => this.t('Mot de passe oublié', 'Forgotten password'));
  }
}
