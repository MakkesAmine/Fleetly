import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogClose, MatDialogRef } from '@angular/material/dialog';
import { Api } from '../../core/api';
import type { PricedClass } from '../../core/api.types';
import { explain } from '../../core/errors';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { addDays } from '../../core/zoned';
import { MoneyField } from '../../ui/money-field';
import { PanelFrame } from '../../ui/panel-frame';
import { Office } from '../office';

/** 4 January 2027 is a Monday: the seven days that follow give the names of the week. */
export const WEEK = Array.from({ length: 7 }, (_, index) => ({
  bit: 1 << index,
  day: addDays('2027-01-04', index),
}));

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton, MatDialogClose, MoneyField, PanelFrame],
  template: `
    <fl-panel-frame [heading]="t('Prix de saison', 'Season price')" [note]="data.name">
      <label class="fl-label"
        >{{ t('Nom', 'Name')
        }}<input
          #label
          class="fl-input"
          type="text"
          maxlength="60"
          [placeholder]="t('Été, week-end…', 'Summer, weekend…')"
          (input)="name.set(label.value)"
      /></label>
      <div class="fl-form">
        <label class="fl-label"
          >{{ t('Du', 'From')
          }}<input #a class="fl-input" type="date" [value]="from()" (change)="from.set(a.value)"
        /></label>
        <label class="fl-label"
          >{{ t('Au', 'To')
          }}<input #b class="fl-input" type="date" [value]="to()" (change)="to.set(b.value)"
        /></label>
      </div>
      <div class="fl-row" role="group" [attr.aria-label]="t('Jours concernés', 'Days concerned')">
        @for (item of week; track item.bit) {
          <button
            type="button"
            class="fl-chip"
            [attr.aria-pressed]="has(item.bit)"
            (click)="toggle(item.bit)"
          >
            {{ format.weekday(item.day) }}
          </button>
        }
      </div>
      <fl-money-field
        [label]="t('Prix par jour, hors taxes', 'Price per day, net of taxes')"
        [(millimes)]="rate"
      />
      <label class="fl-label">
        {{ t('Priorité, de 1 à 100', 'Priority, from 1 to 100') }}
        <input
          #rank
          class="fl-input"
          type="number"
          min="1"
          max="100"
          [value]="priority()"
          (input)="priority.set(+rank.value)"
        />
      </label>
      <p class="fl-quiet">
        {{
          t(
            'Quand deux prix couvrent le même jour, la plus grande priorité gagne.',
            'When two prices cover the same day, the highest priority wins.'
          )
        }}
      </p>
      @if (refusal()) {
        <p class="fl-error" role="alert">{{ refusal() }}</p>
      }
      <ng-container ngProjectAs="[foot]">
        <button
          matButton="filled"
          [disabled]="!name().trim() || !from() || !to() || !days() || !rate()"
          (click)="save()"
        >
          {{ t('Ajouter ce prix', 'Add this price') }}
        </button>
        <button matButton mat-dialog-close>{{ t('Revenir', 'Go back') }}</button>
      </ng-container>
    </fl-panel-frame>
  `,
})
export class RulePanel {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly office = inject(Office);
  private readonly dialog = inject<MatDialogRef<RulePanel, string>>(MatDialogRef);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly data = inject<PricedClass>(MAT_DIALOG_DATA);
  protected readonly week = WEEK;
  protected readonly name = signal('');
  protected readonly from = signal(this.format.today());
  protected readonly to = signal(addDays(this.format.today(), 30));
  protected readonly days = signal(127);
  protected readonly rate = signal(this.data.dailyRateMillimes);
  protected readonly priority = signal(10);
  protected readonly refusal = signal('');

  protected has = (bit: number) => (this.days() & bit) !== 0;
  protected toggle = (bit: number) => this.days.update((days) => days ^ bit);

  protected async save(): Promise<void> {
    try {
      await this.api.post(this.office.api(`classes/${this.data.id}/rules`), {
        name: this.name().trim(),
        startsOn: this.from(),
        endsOn: this.to(),
        weekdays: this.days(),
        dailyRateMillimes: this.rate(),
        priority: this.priority(),
      });
      this.dialog.close(
        this.t(
          'Prix ajouté. Il compte dès la prochaine recherche.',
          'Price added. It counts from the next search.',
        ),
      );
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
    }
  }
}
