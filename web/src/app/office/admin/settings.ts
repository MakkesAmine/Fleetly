import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, linkedSignal } from '@angular/core';
import { form, FormField, FormRoot, max, min, required } from '@angular/forms/signals';
import { MatButton } from '@angular/material/button';
import { Api, kept } from '../../core/api';
import type { AgencySettings, LegalRuleDto, SettingsDto } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { pageTitle } from '../../core/page-title';
import { Field } from '../../ui/field';
import { Say } from '../../ui/say';
import { Office } from '../office';
import { BankForm } from './bank-form';

const EMPTY: AgencySettings = {
  name: '',
  legalName: '',
  address: '',
  city: '',
  taxId: '',
  phone: '',
  email: '',
  opensAt: '08:00',
  closesAt: '19:00',
  preparationMinutes: 0,
  lateToleranceMinutes: 0,
  holdHours: 48,
  freeCancellationHours: 0,
  lateCancellationFeeBp: 0,
  fuelFeeMillimes: 0,
  speedLimitKmh: 110,
  idleAlertMinutes: 5,
  positionRetentionDays: 1,
};

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [BankForm, Field, FormField, FormRoot, MatButton],
  templateUrl: './settings.html',
  styles: `
    form,
    section {
      margin-bottom: 34px;
    }
    h2 {
      margin: 22px 0 12px;
      font-size: 22px;
    }
    textarea {
      min-height: 260px;
      font-size: 14.5px;
    }
    .texts {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(min(100%, 380px), 1fr));
      gap: 20px;
      margin-bottom: 14px;
    }
  `,
})
export default class Settings {
  private readonly api = inject(Api);
  private readonly say = inject(Say);
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  private readonly office = inject(Office);
  private readonly resource = httpResource<SettingsDto>(() =>
    this.office.slug() ? this.office.api('settings') : undefined,
  );
  protected readonly data = kept(this.resource);

  /** Rates are typed as a percentage and amounts in dinars; the server keeps whole numbers. */
  private readonly model = linkedSignal(() => {
    const settings = this.data()?.settings ?? EMPTY;
    return {
      ...settings,
      opensAt: settings.opensAt.slice(0, 5),
      closesAt: settings.closesAt.slice(0, 5),
      feePercent: settings.lateCancellationFeeBp / 100,
      fuelFee: settings.fuelFeeMillimes / 1000,
    };
  });
  protected readonly entry = form(
    this.model,
    (path) => {
      for (const field of [
        path.name,
        path.legalName,
        path.address,
        path.city,
        path.taxId,
        path.phone,
        path.email,
        path.opensAt,
        path.closesAt,
      ])
        required(field);
      min(path.preparationMinutes, 0);
      max(path.preparationMinutes, 1440);
      min(path.lateToleranceMinutes, 0);
      max(path.lateToleranceMinutes, 720);
      min(path.holdHours, 1);
      max(path.holdHours, 168);
      min(path.freeCancellationHours, 0);
      max(path.freeCancellationHours, 720);
      min(path.feePercent, 0);
      max(path.feePercent, 50);
      min(path.fuelFee, 0);
      min(path.speedLimitKmh, 30);
      max(path.speedLimitKmh, 200);
      min(path.idleAlertMinutes, 5);
      max(path.idleAlertMinutes, 1440);
      min(path.positionRetentionDays, 1);
      max(path.positionRetentionDays, 30);
    },
    {
      submission: {
        action: async (field) => {
          const { feePercent, fuelFee, ...settings } = field().value();
          const body: AgencySettings = {
            ...settings,
            lateCancellationFeeBp: Math.round(feePercent * 100),
            fuelFeeMillimes: Math.round(fuelFee * 1000),
          };
          if (
            await this.say.after(
              this.api.put(this.office.api('settings'), body),
              this.t('Réglages enregistrés.', 'Settings saved.'),
            )
          )
            this.reload();
        },
      },
    },
  );

  protected readonly fr = linkedSignal(() => this.data()?.termsFr ?? '');
  protected readonly en = linkedSignal(() => this.data()?.termsEn ?? '');
  protected readonly newTerms = computed(
    () =>
      (this.fr() !== this.data()?.termsFr || this.en() !== this.data()?.termsEn) &&
      this.fr().trim().length >= 50 &&
      this.en().trim().length >= 50,
  );

  constructor() {
    pageTitle(() => this.t('Réglages', 'Settings'));
  }

  protected reload(): void {
    this.resource.reload();
    this.office.agency.resource.reload();
  }

  protected value({ code, value, unit }: LegalRuleDto): string {
    if (code === 'VatRate') return this.format.percent(value / 10_000);
    if (unit.startsWith('millimes')) return this.format.money(value);
    if (unit.startsWith('month')) return `${value} ${this.t('mois', 'months')}`;
    if (unit.startsWith('year')) return `${value} ${this.t('ans', 'years')}`;
    return `${value} ${code === 'MinimumFleet' ? this.t('voitures', 'cars') : unit}`;
  }

  protected async saveTerms(): Promise<void> {
    if (
      await this.say.after(
        this.api.post(this.office.api('terms'), { fr: this.fr(), en: this.en() }),
        this.t('Nouvelle version enregistrée.', 'New version saved.'),
      )
    )
      this.resource.reload();
  }
}
