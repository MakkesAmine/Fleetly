import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  untracked,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatMenu, MatMenuItem, MatMenuTrigger } from '@angular/material/menu';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { kept } from '../core/api';
import type { AlertDto } from '../core/api.types';
import { I18n } from '../core/i18n';
import { Labels } from '../core/labels';
import { Live } from '../core/live';
import { Session } from '../core/session';
import { Agency } from '../storefront/agency';
import { Avatar } from '../ui/avatar';
import { Ground } from '../ui/ground';
import { Icon, IconName } from '../ui/icon';
import { Logo } from '../ui/logo';
import { Office } from './office';

interface Section {
  icon: IconName;
  name: string;
  /** For the bar of a phone. */
  short?: string;
  /** Its pages, the first one opens with the section. */
  pages: { path: string; name: string }[];
}

/** The office: six sections at most on the side, the pages of the open one at the top. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    Avatar,
    Ground,
    Icon,
    Logo,
    MatMenu,
    MatMenuItem,
    MatMenuTrigger,
    RouterLink,
    RouterLinkActive,
    RouterOutlet,
  ],
  providers: [Agency, Live, Office],
  templateUrl: './office-shell.html',
  styleUrl: './office-shell.scss',
})
export default class OfficeShell {
  private readonly router = inject(Router);
  protected readonly i18n = inject(I18n);
  protected readonly t = this.i18n.t;
  protected readonly labels = inject(Labels);
  protected readonly session = inject(Session);
  protected readonly live = inject(Live);
  protected readonly store = inject(Agency);
  protected readonly office = inject(Office);
  readonly agency = input.required<string>();

  private readonly alerts = httpResource<AlertDto[]>(() =>
    this.store.slug() ? this.office.api('alerts') : undefined,
  );
  private readonly known = kept(this.alerts);
  protected readonly open = computed(
    () => this.known()?.filter((alert) => !alert.acknowledgedAt && !alert.closedAt).length ?? 0,
  );

  protected readonly member = computed(() => this.session.memberOf(this.agency()));
  protected readonly others = computed(() =>
    this.session.agencies().filter((agency) => agency.slug !== this.agency()),
  );
  protected readonly job = computed(
    () => this.member()?.jobTitle || this.labels.role(this.office.admin() ? 'Admin' : 'Employee'),
  );

  protected readonly sections = computed<Section[]>(() => [
    {
      icon: 'today',
      name: this.t("Aujourd'hui", 'Today'),
      short: this.t('Jour', 'Today'),
      pages: [
        { path: 'today', name: this.t('Départs et retours', 'Departures and returns') },
        { path: 'alerts', name: this.t('Alertes', 'Alerts') },
      ],
    },
    {
      icon: 'planning',
      name: this.t('Planning', 'Planning'),
      short: this.t('Plan', 'Plan'),
      pages: [
        { path: 'calendar', name: this.t('Calendrier', 'Calendar') },
        { path: 'reservations', name: this.t('Réservations', 'Reservations') },
        { path: 'map', name: this.t('Carte', 'Map') },
      ],
    },
    {
      icon: 'car',
      name: this.t('Parc', 'Fleet'),
      pages: [
        { path: 'fleet', name: this.t('Voitures', 'Cars') },
        { path: 'workshop', name: this.t('Atelier', 'Workshop') },
      ],
    },
    {
      icon: 'person',
      name: this.t('Clients', 'Customers'),
      short: this.t('Clients', 'Clients'),
      pages: [
        { path: 'customers', name: this.t('Fiches', 'Records') },
        { path: 'payments', name: this.t('Paiements', 'Payments') },
        { path: 'invoices', name: this.t('Factures', 'Invoices') },
      ],
    },
    ...(this.office.admin()
      ? ([
          {
            icon: 'money',
            name: this.t('Gestion', 'Business'),
            pages: [
              { path: 'dashboard', name: this.t('Tableau de bord', 'Dashboard') },
              { path: 'prices', name: this.t('Prix', 'Prices') },
              { path: 'expenses', name: this.t('Dépenses', 'Expenses') },
            ],
          },
          {
            icon: 'agency',
            name: this.t('Agence', 'Agency'),
            pages: [
              { path: 'team', name: this.t('Équipe', 'Team') },
              { path: 'settings', name: this.t('Réglages', 'Settings') },
              { path: 'journal', name: this.t('Journal', 'Journal') },
            ],
          },
        ] satisfies Section[])
      : []),
  ]);

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((event) => event instanceof NavigationEnd),
      map((event) => event.urlAfterRedirects),
    ),
    { initialValue: this.router.url },
  );
  protected readonly page = computed(() => this.url().split(/[?#]/)[0].split('/')[3] ?? 'today');
  protected readonly booking = computed(() => /\/reservations\/new\b/.test(this.url()));
  protected readonly section = computed(() =>
    this.sections().find((section) => section.pages.some((page) => page.path === this.page())),
  );

  constructor() {
    effect(() => {
      const slug = this.agency();
      this.store.slug.set(slug);
      untracked(() => void this.live.watch(slug));
    });
    this.live.alerts.subscribe(() => this.alerts.reload());
  }

  protected skip(event: Event): void {
    event.preventDefault();
    document.getElementById('content')?.focus();
  }

  protected turn = () => this.i18n.lang.set(this.i18n.lang() === 'fr' ? 'en' : 'fr');

  protected async leave(): Promise<void> {
    await this.session.signOut();
    await this.router.navigate(['/']);
  }
}
