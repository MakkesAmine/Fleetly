import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogClose, MatDialogRef } from '@angular/material/dialog';
import { Api } from '../../core/api';
import type { ClassRequest, PricedClass, VehicleCategory } from '../../core/api.types';
import { explain } from '../../core/errors';
import { I18n } from '../../core/i18n';
import { keysOf, Labels } from '../../core/labels';
import { MoneyField } from '../../ui/money-field';
import { PanelFrame } from '../../ui/panel-frame';
import { Office } from '../office';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton, MatDialogClose, MoneyField, PanelFrame],
  template: `
    <fl-panel-frame
      [heading]="
        data
          ? t('Prix et conditions', 'Price and conditions')
          : t('Nouvelle catégorie', 'New class')
      "
      [note]="data?.name ?? ''"
    >
      <div class="fl-form">
        <label class="fl-label"
          >{{ t('Nom', 'Name')
          }}<input
            #label
            class="fl-input"
            type="text"
            maxlength="60"
            [value]="name()"
            (input)="name.set(label.value)"
        /></label>
        <label class="fl-label"
          >{{ t('Type de voiture', 'Type of car')
          }}<select #kind class="fl-input" (change)="category.set($any(kind.value))">
            @for (key of categories; track key) {
              <option [value]="key" [selected]="key === category()">
                {{ labels.category(key) }}
              </option>
            }
          </select></label
        >
        <fl-money-field
          [label]="t('Prix par jour, hors taxes', 'Price per day, net of taxes')"
          [(millimes)]="rate"
        />
        <fl-money-field [label]="t('Caution', 'Deposit')" [(millimes)]="deposit" />
        <label class="fl-label"
          >{{ t('Âge minimum du conducteur', 'Minimum age of the driver')
          }}<input
            #years
            class="fl-input"
            type="number"
            min="18"
            max="99"
            [value]="age()"
            (input)="age.set(+years.value)"
        /></label>
        <label class="fl-label"
          >{{ t('Années de permis', 'Years of licence')
          }}<input
            #held
            class="fl-input"
            type="number"
            min="0"
            max="20"
            [value]="licence()"
            (input)="licence.set(+held.value)"
        /></label>
      </div>
      @if (data) {
        <p class="fl-quiet">
          {{
            t(
              'Les réservations déjà faites gardent leur prix.',
              'Reservations already made keep their price.'
            )
          }}
        </p>
      }
      @if (refusal()) {
        <p class="fl-error" role="alert">{{ refusal() }}</p>
      }
      <ng-container ngProjectAs="[foot]">
        <button matButton="filled" [disabled]="!name().trim() || !rate()" (click)="save()">
          {{ t('Enregistrer', 'Save') }}
        </button>
        <button matButton mat-dialog-close>{{ t('Revenir', 'Go back') }}</button>
      </ng-container>
    </fl-panel-frame>
  `,
})
export class ClassPanel {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly office = inject(Office);
  private readonly dialog = inject<MatDialogRef<ClassPanel, string>>(MatDialogRef);
  protected readonly t = this.i18n.t;
  protected readonly labels = inject(Labels);
  protected readonly categories = keysOf.categories;
  /** Null for a new class. */
  protected readonly data = inject<PricedClass | null>(MAT_DIALOG_DATA);
  protected readonly name = signal(this.data?.name ?? '');
  protected readonly category = signal<VehicleCategory>(this.data?.category ?? 'City');
  protected readonly rate = signal(this.data?.dailyRateMillimes ?? 0);
  protected readonly deposit = signal(this.data?.depositMillimes ?? 0);
  protected readonly age = signal(this.data?.minDriverAge ?? 21);
  protected readonly licence = signal(this.data?.minLicenseYears ?? 1);
  protected readonly refusal = signal('');

  protected async save(): Promise<void> {
    try {
      const body: ClassRequest = {
        name: this.name().trim(),
        category: this.category(),
        dailyRateMillimes: this.rate(),
        depositMillimes: this.deposit(),
        minDriverAge: this.age(),
        minLicenseYears: this.licence(),
      };
      await (this.data
        ? this.api.put(this.office.api(`classes/${this.data.id}`), body)
        : this.api.post(this.office.api('classes'), body));
      this.dialog.close(
        this.data
          ? this.t('Prix enregistré.', 'Price saved.')
          : this.t('Catégorie ajoutée.', 'Class added.'),
      );
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
    }
  }
}
