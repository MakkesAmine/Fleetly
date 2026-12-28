import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogClose, MatDialogRef } from '@angular/material/dialog';
import { Api } from '../../core/api';
import type { DamageCaseDto } from '../../core/api.types';
import { explain } from '../../core/errors';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { MoneyField } from '../../ui/money-field';
import { CarBrief, PanelFrame } from '../../ui/panel-frame';
import { Office } from '../office';

export interface DamageData {
  damage: DamageCaseDto;
  car: CarBrief;
}

/** A damage case: estimate, then the real cost when the car is repaired. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton, MatDialogClose, MoneyField, PanelFrame],
  template: `
    <fl-panel-frame [heading]="t('Dossier de dégât', 'Damage case')" [car]="car">
      <p class="fl-state" [attr.data-state]="data.status">{{ labels.damageCase(data.status) }}</p>
      <dl class="fl-facts">
        <dt>{{ t('Ouvert le', 'Opened on') }}</dt>
        <dd>
          {{
            format.shortDay(data.openedAt) +
              (data.reservationCode ? ', ' + data.reservationCode : '')
          }}
        </dd>
        <dt>{{ t('Franchise du contrat', 'Excess of the contract') }}</dt>
        <dd>{{ format.money(data.excessMillimes) }}</dd>
        <dt>{{ t('Gardé sur la caution', 'Kept from the deposit') }}</dt>
        <dd>{{ format.money(data.chargedMillimes) }}</dd>
      </dl>
      <section>
        <h3>{{ t('Le constat et le devis', 'Findings and estimate') }}</h3>
        <label class="fl-label"
          >{{ t('Description', 'Description')
          }}<textarea
            #words
            class="fl-input"
            maxlength="1000"
            [value]="description()"
            (input)="description.set(words.value)"
          ></textarea>
        </label>
        <fl-money-field [label]="t('Devis', 'Estimate')" [(millimes)]="estimate" />
        <button matButton="outlined" [disabled]="description().trim().length < 2" (click)="save()">
          {{ t('Enregistrer', 'Save') }}
        </button>
      </section>
      <section>
        <h3>{{ t('La voiture est réparée', 'The car is repaired') }}</h3>
        <div class="fl-form">
          <fl-money-field
            [label]="t('Coût de la réparation', 'Cost of the repair')"
            [(millimes)]="cost"
          />
          <label class="fl-label"
            >{{ t('Garage', 'Garage')
            }}<input
              #garage
              class="fl-input"
              type="text"
              maxlength="120"
              (input)="place.set(garage.value)"
          /></label>
        </div>
      </section>
      @if (refusal()) {
        <p class="fl-error" role="alert">{{ refusal() }}</p>
      }
      <ng-container ngProjectAs="[foot]">
        <button matButton="filled" (click)="close()">
          {{ t('Clore le dossier', 'Close the case') }}
        </button>
        <button matButton mat-dialog-close>{{ t('Revenir', 'Go back') }}</button>
      </ng-container>
    </fl-panel-frame>
  `,
  styles: `
    section {
      display: grid;
      gap: 12px;
      justify-items: start;
      padding: 16px;
      border-radius: 16px;
      background: var(--fl-limewash);
    }
    section > * {
      width: 100%;
    }
    section > button {
      width: auto;
    }
    h3 {
      font-size: 18px;
    }
  `,
})
export class DamagePanel {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly dialog = inject<MatDialogRef<DamagePanel, string>>(MatDialogRef);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly data = inject<DamageData>(MAT_DIALOG_DATA).damage;
  protected readonly car = inject<DamageData>(MAT_DIALOG_DATA).car;
  private readonly url = inject(Office).api(`damages/${this.data.id}`);

  protected readonly description = signal(this.data.description);
  protected readonly estimate = signal(this.data.estimateMillimes ?? 0);
  protected readonly cost = signal(this.data.estimateMillimes ?? 0);
  protected readonly place = signal('');
  protected readonly refusal = signal('');

  protected save = () =>
    this.run(
      this.api.put(this.url, {
        description: this.description().trim(),
        estimateMillimes: this.estimate() || null,
      }),
      this.t('Dossier enregistré.', 'Case saved.'),
    );

  protected close = () =>
    this.run(
      this.api.post(`${this.url}/closing`, {
        repairMillimes: this.cost(),
        garage: this.place().trim(),
      }),
      this.t('Dossier clos, dépense notée.', 'Case closed, expense recorded.'),
    );

  private async run(work: Promise<unknown>, message: string): Promise<void> {
    try {
      await work;
      this.dialog.close(message);
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
    }
  }
}
