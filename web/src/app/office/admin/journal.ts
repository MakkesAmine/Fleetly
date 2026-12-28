import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { MatButton } from '@angular/material/button';
import type { JournalEntry, JournalPage, PaymentMethod } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { pageTitle } from '../../core/page-title';
import { Office } from '../office';

const ACTIONS: Record<string, [string, string]> = {
  'contract.signed': ['Contrat signé', 'Contract signed'],
  'contract.filled': ['Contrat rempli', 'Contract filled in'],
  'contract.sent': ['Contrat envoyé au client', 'Contract sent to the customer'],
  'contract.amended': ['Avenant signé', 'Amendment signed'],
  'agency.opened': ['Agence ouverte', 'Agency opened'],
  'rental.closed': ['Contrat clos', 'Contract closed'],
  'reservation.created': ['Réservation au comptoir', 'Reservation at the desk'],
  'reservation.confirmed': [
    'Réservation confirmée sans avance',
    'Reservation confirmed without advance',
  ],
  'payment.received': ['Paiement reçu', 'Payment received'],
  'payment.refunded': ['Somme rendue', 'Amount given back'],
  'payment.corrected': ['Paiement corrigé', 'Payment corrected'],
  'reservation.cancelled': ['Réservation annulée', 'Reservation cancelled'],
  'reservation.moved': ['Voiture changée', 'Car changed'],
  'reservation.late': ['Retard annoncé', 'Delay announced'],
  'vehicle.added': ['Voiture ajoutée', 'Car added'],
  'vehicle.changed': ['Fiche d’une voiture modifiée', 'Record of a car changed'],
  'vehicle.left': ['Voiture sortie du parc', 'Car left the fleet'],
  'vehicle.blocked': ['Voiture bloquée', 'Car blocked'],
  'vehicle.released': ['Voiture libérée', 'Car released'],
  'vehicle.maintenance': ['Entretien fait', 'Maintenance done'],
  'vehicle.odometer': ['Compteur corrigé', 'Odometer corrected'],
  'vehicle.paper': ['Papier renouvelé', 'Paper renewed'],
  'damage.closed': ['Dégât clos', 'Damage closed'],
  'price.changed': ['Prix modifié', 'Price changed'],
  'price.class_added': ['Catégorie ajoutée', 'Class added'],
  'price.class_removed': ['Catégorie supprimée', 'Class deleted'],
  'price.rule': ['Prix de saison ajouté', 'Season price added'],
  'price.rule_removed': ['Prix de saison retiré', 'Season price removed'],
  'expense.removed': ['Dépense retirée', 'Expense removed'],
  'register.exported': ['Registre exporté', 'Register exported'],
  'customer.anonymized': ['Données d’un client effacées', 'Data of a customer erased'],
  'team.invited': ['Invitation créée', 'Invitation created'],
  'team.role': ['Rôle modifié', 'Role changed'],
  'team.removed': ['Personne retirée', 'Person removed'],
  'settings.changed': ['Réglages modifiés', 'Settings changed'],
  'settings.bank': ['Compte bancaire enregistré', 'Bank account saved'],
  'settings.bank_removed': ['Compte bancaire retiré', 'Bank account removed'],
  'terms.changed': ['Conditions modifiées', 'Terms changed'],
  'zone.added': ['Zone ajoutée', 'Area added'],
  'zone.removed': ['Zone retirée', 'Area removed'],
};

/** Who did what, and when. Nothing here can be changed, not even by an administrator. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton],
  template: `
    <div class="fl-page-head">
      <div>
        <h1>{{ t('Journal', 'Journal') }}</h1>
        <p>
          {{
            t(
              'Qui a fait quoi, et quand. Rien ne s’y modifie ni ne s’y efface.',
              'Who did what, and when. Nothing here can be changed or erased.'
            )
          }}
        </p>
      </div>
    </div>
    <div
      class="fl-table-box"
      tabindex="0"
      role="group"
      [attr.aria-label]="t('Tableau, défilable', 'Table, scrollable')"
    >
      <table class="fl-table">
        <thead>
          <tr>
            <th>{{ t('Quand', 'When') }}</th>
            <th>{{ t('Qui', 'Who') }}</th>
            <th>{{ t('Action', 'Action') }}</th>
            <th>{{ t('Sur', 'On') }}</th>
            <th>{{ t('Détail', 'Detail') }}</th>
          </tr>
        </thead>
        <tbody>
          @for (row of rows(); track $index) {
            <tr>
              <td class="fl-num">{{ format.shortDay(row.at) }} {{ format.time(row.at) }}</td>
              <td>{{ row.userName }}</td>
              <td>
                <strong>{{ action(row) }}</strong>
              </td>
              <td>{{ subject(row) }}</td>
              <td class="fl-quiet">{{ detail(row) }}</td>
            </tr>
          } @empty {
            <tr>
              <td colspan="5" class="fl-quiet">
                {{
                  page.isLoading()
                    ? t('Chargement…', 'Loading…')
                    : t('Rien encore.', 'Nothing yet.')
                }}
              </td>
            </tr>
          }
        </tbody>
      </table>
    </div>
    @if (next()) {
      <p>
        <button matButton="outlined" [disabled]="page.isLoading()" (click)="after.set(next())">
          {{ t('Voir la suite', 'Show more') }}
        </button>
      </p>
    }
  `,
  styles: `
    p button {
      margin-top: 18px;
    }
  `,
})
export default class Journal {
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  private readonly labels = inject(Labels);
  private readonly office = inject(Office);
  protected readonly after = signal<string | null>(null);
  protected readonly page = httpResource<JournalPage>(() =>
    this.office.slug()
      ? {
          url: this.office.api('journal'),
          params: { ...(this.after() && { after: this.after()! }) },
        }
      : undefined,
  );
  protected readonly rows = signal<JournalEntry[]>([]);
  protected readonly next = signal<string | null>(null);

  constructor() {
    pageTitle(() => this.t('Journal', 'Journal'));
    effect(() => {
      if (!this.page.hasValue()) return;
      const page = this.page.value();
      untracked(() => {
        this.rows.update((rows) => (this.after() ? [...rows, ...page.items] : page.items));
        this.next.set(page.next);
      });
    });
  }

  protected action(row: JournalEntry): string {
    const words = ACTIONS[row.action];
    return words ? this.t(...words) : row.action;
  }

  /** An identifier says nothing to a reader: it stays in the database. */
  protected subject = (row: JournalEntry) =>
    /^[0-9a-f-]{36}$/.test(row.subject) ? '' : row.subject;

  protected detail(row: JournalEntry): string {
    const { from, to, amount, rate, kept, reason, method, ...others } = row.details;
    const money = row.action.startsWith('price.changed');
    const show = (value: string) => (money ? this.format.money(Number(value)) : value);
    return [
      from && to ? `${show(from)} → ${show(to)}` : '',
      reason === 'late'
        ? this.t('client précédent en retard', 'previous customer late')
        : reason === 'workshop'
          ? this.t('voiture à l’atelier', 'car in the workshop')
          : reason,
      amount || rate ? this.format.money(Number(amount ?? rate)) : '',
      method ? this.labels.method(method as PaymentMethod).toLowerCase() : '',
      Number(kept)
        ? `${this.t('caution gardée', 'deposit kept')} ${this.format.money(Number(kept))}`
        : '',
      ...Object.values(others),
    ]
      .filter(Boolean)
      .join(', ');
  }
}
