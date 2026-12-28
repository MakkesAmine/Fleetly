import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  debounced,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import type { OfficeReservation, ReservationPage, ReservationStatus } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { keysOf, Labels } from '../../core/labels';
import { pageTitle } from '../../core/page-title';
import { Office } from '../office';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton, RouterLink],
  template: `
    <div class="fl-page-head">
      <div>
        <h1>{{ t('Réservations', 'Reservations') }}</h1>
      </div>
      <a matButton="filled" [routerLink]="office.page('reservations', 'new')">{{
        t('Nouvelle réservation', 'New reservation')
      }}</a>
    </div>
    <div class="fl-row filters">
      <input
        class="fl-input"
        type="search"
        #find
        (input)="search.set(find.value)"
        [placeholder]="t('Nom, code, téléphone ou plaque', 'Name, code, phone or plate')"
        [attr.aria-label]="t('Chercher une réservation', 'Search a reservation')"
      />
      <button
        type="button"
        class="fl-chip"
        [attr.aria-pressed]="!status()"
        (click)="status.set(null)"
      >
        {{ t('Toutes', 'All') }}
      </button>
      @for (key of statuses; track key) {
        <button
          type="button"
          class="fl-chip"
          [attr.aria-pressed]="status() === key"
          (click)="status.set(key)"
        >
          {{ labels.status(key) }}
        </button>
      }
    </div>
    <div
      class="fl-table-box"
      tabindex="0"
      role="group"
      [attr.aria-label]="t('Tableau, défilable', 'Table, scrollable')"
    >
      <table class="fl-table" [attr.aria-busy]="page.isLoading()">
        <thead>
          <tr>
            <th>{{ t('Client', 'Customer') }}</th>
            <th>{{ t('Voiture', 'Car') }}</th>
            <th>{{ t('Départ', 'Departure') }}</th>
            <th>{{ t('Retour', 'Return') }}</th>
            <th>{{ t('État', 'State') }}</th>
            <th class="right">{{ t('Prix', 'Price') }}</th>
          </tr>
        </thead>
        <tbody>
          @for (r of rows(); track r.id) {
            <tr>
              <td>
                <a class="fl-link" [routerLink]="office.page('reservations', r.id)">{{
                  r.customerName
                }}</a><br /><span class="fl-quiet fl-num">{{ r.code }}</span>
              </td>
              <td>
                {{ r.vehicleName }}<br /><span class="fl-quiet">{{ r.className }}</span>
              </td>
              <td class="fl-num">{{ format.moment(r.startsAt) }}</td>
              <td class="fl-num">{{ format.moment(r.endsAt) }}</td>
              <td>
                <span class="fl-state" [attr.data-state]="r.status">{{
                  labels.status(r.status)
                }}</span>
              </td>
              <td class="right">{{ format.money(r.totalMillimes) }}</td>
            </tr>
          } @empty {
            @if (!page.isLoading()) {
              <tr>
                <td colspan="6" class="fl-quiet">
                  {{ t('Aucune réservation ne correspond.', 'No reservation matches.') }}
                </td>
              </tr>
            }
          }
        </tbody>
      </table>
    </div>
    @if (next()) {
      <p class="more">
        <button matButton="outlined" [disabled]="page.isLoading()" (click)="after.set(next())">
          {{ t('Voir la suite', 'Show more') }}
        </button>
      </p>
    }
  `,
  styles: `
    .filters {
      margin-bottom: 18px;
    }
    .filters input {
      width: 300px;
    }
    .more {
      margin-top: 18px;
    }
  `,
})
export default class Reservations {
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly office = inject(Office);
  protected readonly statuses = keysOf.statuses;

  protected readonly status = signal<ReservationStatus | null>(null);
  protected readonly search = signal('');
  private readonly asked = debounced(this.search, 250);
  protected readonly after = signal<string | null>(null);
  private readonly filter = computed(() => ({
    status: this.status(),
    search: (this.asked.hasValue() ? this.asked.value() : '').trim(),
  }));

  protected readonly page = httpResource<ReservationPage>(() => {
    if (!this.office.slug()) return undefined;
    const { status, search } = this.filter();
    return {
      url: this.office.api('reservations'),
      params: {
        ...(status && { status }),
        ...(search && { search }),
        ...(this.after() && { after: this.after()! }),
      },
    };
  });
  protected readonly rows = signal<OfficeReservation[]>([]);
  protected readonly next = signal<string | null>(null);

  constructor() {
    pageTitle(() => this.t('Réservations', 'Reservations'));
    // Another filter starts the list again; "show more" adds to it.
    effect(() => {
      this.filter();
      this.after.set(null);
    });
    effect(() => {
      if (!this.page.hasValue()) return;
      const page = this.page.value();
      untracked(() => {
        this.rows.update((rows) =>
          this.after()
            ? [...rows, ...page.items.filter((item) => !rows.some((row) => row.id === item.id))]
            : page.items,
        );
        this.next.set(page.next);
      });
    });
  }
}
