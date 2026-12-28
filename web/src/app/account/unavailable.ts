import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { Router } from '@angular/router';
import { I18n } from '../core/i18n';
import { pageTitle } from '../core/page-title';
import { Door } from './door';

/** The server could not say who is there: nobody is signed out for that. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Door, MatButton],
  template: `
    <fl-door>
      <h1>{{ t('Un instant', 'One moment') }}</h1>
      <p>
        {{
          t(
            "Le serveur ne répond pas pour l'instant. Vous êtes toujours connecté.",
            'The server does not answer right now. You are still signed in.'
          )
        }}
      </p>
      <p>
        <button matButton="filled" (click)="again()">{{ t('Réessayer', 'Try again') }}</button>
      </p>
    </fl-door>
  `,
  styles: `
    h1 {
      font-size: clamp(30px, 3.2vw, 44px);
    }
  `,
})
export default class Unavailable {
  private readonly router = inject(Router);
  protected readonly t = inject(I18n).t;
  readonly next = input('/');

  constructor() {
    pageTitle(() => this.t('Un instant', 'One moment'));
  }

  /** The guard of the page asks the server again. Only a path of this site is followed. */
  protected again(): void {
    void this.router.navigateByUrl(/^\/(?!\/)/.test(this.next()) ? this.next() : '/');
  }
}
