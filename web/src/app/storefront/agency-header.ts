import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { I18n } from '../core/i18n';
import { Session } from '../core/session';
import { LanguageSwitch } from '../ui/language-switch';
import { Agency } from './agency';

@Component({
  selector: 'fl-agency-header',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [LanguageSwitch, RouterLink],
  template: `
    <header>
      <a class="name" [routerLink]="['/a', agency.slug()]">{{ agency.profile()?.name ?? '…' }}</a>
      <nav [attr.aria-label]="t('Menu', 'Menu')">
        @if (member()) {
          <a [routerLink]="['/office', agency.slug()]">{{
            t("Espace de l'agence", 'Agency office')
          }}</a>
        }
        <a [routerLink]="['/a', agency.slug(), 'me']">{{
          t('Mes réservations', 'My reservations')
        }}</a>
        <a class="extra" [routerLink]="['/a', agency.slug(), 'terms']">{{
          t('Contact et conditions', 'Contact and terms')
        }}</a>
        @if (session.account(); as account) {
          <a routerLink="/account">{{ account.fullName.split(' ')[0] }}</a>
        } @else {
          <a routerLink="/sign-in" [queryParams]="{ next: '/a/' + agency.slug() + '/me' }">{{
            t('Se connecter', 'Sign in')
          }}</a>
        }
        <fl-language-switch />
      </nav>
    </header>
  `,
  styles: `
    header {
      display: flex;
      flex-wrap: wrap;
      gap: 4px 26px;
      align-items: center;
      padding: 18px clamp(18px, 4vw, 56px);
      font-weight: 600;
    }
    .name {
      margin-right: auto;
      font: 800 27px/1.1 var(--fl-display);
      font-stretch: 118%;
      letter-spacing: -0.02em;
      text-decoration: none;
    }
    nav {
      display: flex;
      flex-wrap: wrap;
      gap: 2px 24px;
      align-items: center;
    }
    a {
      padding: 6px 0;
      color: inherit;
      text-decoration: none;
    }
    nav a:hover {
      text-decoration: underline;
      text-underline-offset: 4px;
    }
    @media (max-width: 620px) {
      nav {
        gap: 0 18px;
        font-size: 15px;
      }
      .extra {
        display: none;
      }
    }
  `,
})
export class AgencyHeader {
  protected readonly t = inject(I18n).t;
  protected readonly agency = inject(Agency);
  protected readonly session = inject(Session);
  protected readonly member = computed(() => this.session.memberOf(this.agency.slug()));
}
