import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogClose, MatDialogRef } from '@angular/material/dialog';
import { Api } from '../../core/api';
import type { MaintenanceDue, MaintenanceTask } from '../../core/api.types';
import { explain } from '../../core/errors';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { keysOf, Labels } from '../../core/labels';
import { Icon } from '../../ui/icon';
import { MoneyField } from '../../ui/money-field';
import { CarBrief, PanelFrame } from '../../ui/panel-frame';
import { Office } from '../office';
import { Due } from './due';

const RANK = { Overdue: 0, Soon: 1, Fine: 2 };

export interface MaintenanceData {
  vehicleId: string;
  car: CarBrief;
  odometerKm: number;
  tasks: MaintenanceTask[];
  /** Where each job stands, when it is known. Those that press come first. */
  due: { task: MaintenanceTask; due: MaintenanceDue }[];
  /** The workshop line of the calendar that ends with this work. */
  blockId?: string;
}

/** What the garage did: the plan starts again from here, and the cost goes to the expenses. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Due, Icon, MatButton, MatDialogClose, MoneyField, PanelFrame],
  template: `
    <fl-panel-frame [heading]="t('Entretien fait', 'Maintenance done')" [car]="data.car">
      <fieldset>
        <legend>
          {{ t('Qu’est-ce qui a été fait ?', 'What was done?') }}
          @if (tasks().length) {
            <span class="fl-count">{{ tasks().length }}</span>
          }
        </legend>
        @for (row of rows; track row.task) {
          <label [attr.data-level]="row.due?.level">
            <input
              type="checkbox"
              class="fl-visually-hidden"
              [checked]="tasks().includes(row.task)"
              (change)="toggle(row.task)"
            />
            <fl-icon name="check" />
            <span
              ><strong>{{ labels.task(row.task) }}</strong>
              @if (row.due; as due) {
                <fl-due [due]="due" />
              }
            </span>
          </label>
        }
      </fieldset>
      <div class="fl-form">
        <label class="fl-label"
          >{{ t('Fait le', 'Done on')
          }}<input
            #day
            class="fl-input"
            type="date"
            [max]="format.today()"
            [value]="doneOn()"
            (change)="doneOn.set(day.value)"
        /></label>
        <label class="fl-label"
          >{{ t('Kilométrage', 'Odometer')
          }}<input
            #km
            class="fl-input"
            type="number"
            min="0"
            [value]="odometer()"
            (input)="odometer.set(+km.value)"
        /></label>
        <fl-money-field [label]="t('Coût total', 'Total cost')" [(millimes)]="cost" />
        <label class="fl-label"
          >{{ t('Garage', 'Garage')
          }}<input
            #garage
            class="fl-input"
            type="text"
            maxlength="120"
            (input)="place.set(garage.value)"
        /></label>
        <label class="fl-label wide"
          >{{ t('Remarque', 'Note')
          }}<textarea
            #words
            class="fl-input"
            maxlength="1000"
            (input)="note.set(words.value)"
          ></textarea>
        </label>
      </div>
      <p class="fl-quiet">
        {{
          t(
            'Le coût va dans les dépenses. Les travaux cochés repartent de ce kilométrage.',
            'The cost goes to the expenses. The jobs ticked start again from this odometer reading.'
          )
        }}
      </p>
      @if (refusal()) {
        <p class="fl-error" role="alert">{{ refusal() }}</p>
      }
      <ng-container ngProjectAs="[foot]">
        <button
          matButton="filled"
          [disabled]="busy() || !tasks().length || !doneOn()"
          (click)="save()"
        >
          {{ t("Enregistrer l'entretien", 'Record the maintenance') }}
        </button>
        <button matButton mat-dialog-close>{{ t('Revenir', 'Go back') }}</button>
      </ng-container>
    </fl-panel-frame>
  `,
  styles: `
    fieldset {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(200px, 1fr));
      gap: 8px;
      min-width: 0;
      margin: 0;
      padding: 0;
      border: 0;
    }
    legend {
      margin-bottom: 8px;
      padding: 0;
      font-weight: 650;
    }
    label:has(> fl-icon) {
      display: flex;
      gap: 11px;
      align-items: center;
      padding: 10px 12px;
      border-radius: 14px;
      box-shadow: inset 0 0 0 1.5px var(--fl-line);
      line-height: 1.3;
      cursor: pointer;
      transition:
        background 0.2s,
        box-shadow 0.2s;
    }
    label:has(> fl-icon):hover {
      background: var(--fl-limewash);
    }
    label:has(:checked) {
      background: var(--fl-azure-light);
      box-shadow: inset 0 0 0 2px var(--fl-petrol);
    }
    label:has(:focus-visible) {
      outline: 3px solid var(--fl-petrol);
      outline-offset: 2px;
    }
    fl-icon {
      flex: none;
      padding: 3px;
      border-radius: 50%;
      background: #e3edf0;
      color: transparent;
    }
    :checked + fl-icon {
      background: var(--fl-petrol);
      color: var(--fl-white);
    }
    strong {
      display: block;
      font-weight: 620;
    }
    fl-due {
      font-size: 14px;
    }
  `,
})
export class MaintenancePanel {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly office = inject(Office);
  private readonly dialog = inject<MatDialogRef<MaintenancePanel, string>>(MatDialogRef);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly data = inject<MaintenanceData>(MAT_DIALOG_DATA);
  protected readonly rows = keysOf.tasks
    .map((task) => ({ task, due: this.data.due.find((row) => row.task === task)?.due }))
    .sort((a, b) => RANK[a.due?.level ?? 'Fine'] - RANK[b.due?.level ?? 'Fine']);

  protected readonly tasks = signal<MaintenanceTask[]>(this.data.tasks);
  protected readonly doneOn = signal(this.format.today());
  protected readonly odometer = signal(this.data.odometerKm);
  protected readonly cost = signal(0);
  protected readonly place = signal('');
  protected readonly note = signal('');
  protected readonly busy = signal(false);
  protected readonly refusal = signal('');

  protected toggle(task: MaintenanceTask): void {
    this.tasks.update((tasks) =>
      tasks.includes(task) ? tasks.filter((other) => other !== task) : [...tasks, task],
    );
  }

  protected async save(): Promise<void> {
    this.busy.set(true);
    try {
      await this.api.post(this.office.api(`vehicles/${this.data.vehicleId}/maintenance`), {
        tasks: this.tasks(),
        doneOn: this.doneOn(),
        odometerKm: this.odometer(),
        costMillimes: this.cost(),
        garage: this.place().trim(),
        note: this.note().trim(),
        blockId: this.data.blockId ?? null,
      });
      this.dialog.close(
        this.t(
          'Entretien enregistré, le plan repart de là.',
          'Maintenance recorded, the plan starts again from here.',
        ),
      );
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
    } finally {
      this.busy.set(false);
    }
  }
}
