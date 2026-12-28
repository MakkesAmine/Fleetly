import { ChangeDetectionStrategy, Component, effect, inject, input } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { I18n } from '../core/i18n';
import { Logo } from '../ui/logo';
import { Agency } from './agency';

/** The storefront of one agency. Its legal name and address close every page: people know whom they pay. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Logo, RouterLink, RouterOutlet],
  providers: [Agency],
  template: `
    @if (store.resource.error() && !store.profile()) {
      <main class="lost">
        <h1>{{ t("Cette agence n'existe pas", 'This agency does not exist') }}</h1>
        <p>
          <a class="fl-link" routerLink="/">{{ t('Voir les agences', 'See the agencies') }}</a>
        </p>
      </main>
    } @else {
      <router-outlet />
      <footer class="fl-dark">
        @if (store.profile(); as agency) {
          <address>
            <strong>{{ agency.legalName }}</strong><br />
            {{ agency.address }}, {{ agency.city }}<br />
            {{ t('Matricule fiscal', 'Tax number') }} {{ agency.taxId }}
          </address>
          <address>
            {{ agency.phone }}<br />{{ agency.email }}<br />
            {{ t('Ouvert tous les jours de', 'Open every day from') }}
            {{ agency.opensAt.slice(0, 5) }} {{ t('à', 'to') }} {{ agency.closesAt.slice(0, 5) }}
          </address>
          <nav>
            <a [routerLink]="['/a', agency.slug, 'terms']">{{
              t('Conditions de location', 'Rental terms')
            }}</a>
            <a routerLink="/" class="made"
              ><fl-logo />{{ t('Géré avec Fleetly', 'Runs on Fleetly') }}</a
            >
          </nav>
        }
      </footer>
    }
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      min-height: 100vh;
    }
    footer {
      display: flex;
      flex-wrap: wrap;
      gap: 20px clamp(32px, 7vw, 110px);
      margin-top: auto;
      padding: 34px clamp(18px, 4vw, 56px) 40px;
      background: var(--fl-petrol);
      color: #ddebef;
      font-size: 15px;
    }
    address {
      font-style: normal;
    }
    strong {
      color: var(--fl-white);
    }
    nav {
      display: grid;
      gap: 8px;
      align-content: start;
      margin-left: auto;
    }
    a {
      color: inherit;
    }
    .made {
      display: flex;
      gap: 9px;
      align-items: center;
      color: var(--fl-white);
      font-weight: 600;
      text-decoration: none;
    }
    fl-logo {
      width: 24px;
    }
    .lost {
      padding: 18vh 24px;
      text-align: center;
    }
    @media (max-width: 620px) {
      nav {
        margin-left: 0;
      }
    }
  `,
})
export default class AgencyShell {
  protected readonly t = inject(I18n).t;
  protected readonly store = inject(Agency);
  readonly agency = input.required<string>();

  constructor() {
    effect(() => this.store.slug.set(this.agency()));
  }
}
