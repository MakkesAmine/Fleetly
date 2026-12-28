import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { Api, kept } from '../../core/api';
import type {
  ExpenseCategory,
  ExpenseDto,
  FleetVehicle,
  MaintenanceTask,
} from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { keysOf, Labels } from '../../core/labels';
import { pageTitle } from '../../core/page-title';
import { Ask } from '../../ui/ask';
import { MoneyField } from '../../ui/money-field';
import { MonthTurn } from '../../ui/month-turn';
import { Say } from '../../ui/say';
import { Office } from '../office';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton, MoneyField, MonthTurn],
  template: `
    <div class="fl-page-head">
      <div>
        <h1>{{ t('Dépenses', 'Expenses') }}</h1>
        <p>{{ format.month(month()) }}{{ t(' :', ':') }} {{ format.money(total()) }}</p>
      </div>
      <fl-month-turn [(month)]="month" />
    </div>
    <section class="fl-sheet">
      <h2>{{ t('Ajouter une dépense', 'Add an expense') }}</h2>
      <div class="entry">
        <label class="fl-label">
          {{ t('Type', 'Kind') }}
          <select #kind class="fl-input" (change)="category.set($any(kind.value))">
            @for (key of categories; track key) {
              <option [value]="key" [selected]="key === category()">
                {{ labels.expense(key) }}
              </option>
            }
          </select>
        </label>
        <fl-money-field [label]="t('Montant', 'Amount')" [(millimes)]="amount" />
        <label class="fl-label"
          >{{ t('Date', 'Date')
          }}<input
            #day
            class="fl-input"
            type="date"
            [value]="spentOn()"
            (change)="spentOn.set(day.value)"
        /></label>
        <label class="fl-label">
          {{ t('Voiture (facultatif)', 'Car (optional)') }}
          <select #car class="fl-input" (change)="vehicle.set(car.value)">
            <option value="">{{ t('Toute l’agence', 'The whole agency') }}</option>
            @for (row of fleet(); track row.id) {
              <option [value]="row.id" [selected]="row.id === vehicle()">
                {{ row.name }}, {{ row.plate }}
              </option>
            }
          </select>
        </label>
        <label class="fl-label"
          >{{ t('Note', 'Note')
          }}<input
            #words
            class="fl-input"
            type="text"
            maxlength="300"
            [value]="note()"
            (input)="note.set(words.value)"
        /></label>
        <button matButton="filled" [disabled]="!amount() || !spentOn() || adding()" (click)="add()">
          {{ t('Ajouter', 'Add') }}
        </button>
      </div>
    </section>
    <div
      class="fl-table-box"
      tabindex="0"
      role="group"
      [attr.aria-label]="t('Tableau, défilable', 'Table, scrollable')"
    >
      <table class="fl-table">
        <thead>
          <tr>
            <th>{{ t('Date', 'Date') }}</th>
            <th>{{ t('Type', 'Kind') }}</th>
            <th>{{ t('Voiture', 'Car') }}</th>
            <th>{{ t('Note', 'Note') }}</th>
            <th class="right">{{ t('Montant', 'Amount') }}</th>
            <th>
              <span class="fl-visually-hidden">{{ t('Actions', 'Actions') }}</span>
            </th>
          </tr>
        </thead>
        <tbody>
          @for (row of rows(); track row.id) {
            <tr>
              <td class="fl-num">{{ format.shortDay(row.spentOn) }}</td>
              <td>{{ labels.expense(row.category) }}</td>
              <td>{{ row.vehicleName }}</td>
              <td>{{ about(row) }}</td>
              <td class="right">{{ format.money(row.amountMillimes) }}</td>
              <td class="right">
                @if (!row.linked) {
                  <button type="button" class="fl-link" (click)="remove(row)">
                    {{ t('Retirer', 'Remove') }}
                  </button>
                }
              </td>
            </tr>
          } @empty {
            <tr>
              <td colspan="6" class="fl-quiet">
                {{ t('Aucune dépense ce mois-ci.', 'No expense this month.') }}
              </td>
            </tr>
          }
        </tbody>
      </table>
    </div>
  `,
  styles: `
    section {
      margin-bottom: 24px;
    }
    .entry {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(180px, 1fr));
      gap: 14px;
      align-items: end;
    }
    .entry button {
      justify-self: start;
    }
  `,
})
export default class Expenses {
  private readonly api = inject(Api);
  private readonly ask = inject(Ask);
  private readonly say = inject(Say);
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  private readonly office = inject(Office);
  protected readonly categories = keysOf.expenses;
  protected readonly month = signal(this.format.today().slice(0, 7));
  private readonly resource = httpResource<ExpenseDto[]>(() =>
    this.office.slug()
      ? { url: this.office.api('expenses'), params: { month: this.month() } }
      : undefined,
  );
  protected readonly rows = kept(this.resource);
  protected readonly total = computed(() =>
    (this.rows() ?? []).reduce((sum, row) => sum + row.amountMillimes, 0),
  );
  protected readonly fleet = kept(
    httpResource<FleetVehicle[]>(() =>
      this.office.slug() ? this.office.api('vehicles') : undefined,
    ),
  );

  protected readonly category = signal<ExpenseCategory>('Fuel');
  protected readonly amount = signal(0);
  protected readonly spentOn = signal(this.format.today());
  protected readonly vehicle = signal('');
  protected readonly note = signal('');

  constructor() {
    pageTitle(() => this.t('Dépenses', 'Expenses'));
  }

  /** Written by the maintenance log as names of tasks: said in the language of the reader. */
  protected about = (row: ExpenseDto) =>
    row.note
      .split(', ')
      .map((word) => keysOf.tasks.find((task) => task === word))
      .every(Boolean)
      ? row.note
          .split(', ')
          .map((word) => this.labels.task(word as MaintenanceTask))
          .join(', ')
      : row.note;

  protected readonly adding = signal(false);

  protected async add(): Promise<void> {
    const body = {
      category: this.category(),
      amountMillimes: this.amount(),
      spentOn: this.spentOn(),
      note: this.note().trim(),
      vehicleId: this.vehicle() || null,
    };
    this.adding.set(true);
    const added = await this.say.after(
      this.api.post(this.office.api('expenses'), body),
      this.t('Dépense ajoutée.', 'Expense added.'),
    );
    this.adding.set(false);
    if (!added) return;
    this.amount.set(0);
    this.note.set('');
    this.month.set(this.spentOn().slice(0, 7));
    this.resource.reload();
  }

  protected async remove(row: ExpenseDto): Promise<void> {
    const yes = await this.ask.confirm({
      title: this.t('Retirer cette dépense ?', 'Remove this expense?'),
      text: `${this.labels.expense(row.category)}, ${this.format.money(row.amountMillimes)}`,
      yes: this.t('Retirer', 'Remove'),
      serious: true,
    });
    if (yes && (await this.say.after(this.api.delete(this.office.api(`expenses/${row.id}`)))))
      this.resource.reload();
  }
}
