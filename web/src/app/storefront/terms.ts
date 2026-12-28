import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { Format } from '../core/format';
import { I18n } from '../core/i18n';
import { publicPage } from '../core/page-title';
import { Agency } from './agency';
import { AgencyHeader } from './agency-header';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AgencyHeader],
  template: `
    <fl-agency-header />
    <main>
      @if (agency.profile(); as profile) {
        <h1>{{ t('Contact et conditions', 'Contact and terms') }}</h1>
        <dl class="fl-facts">
          <dt>{{ t('Agence', 'Agency') }}</dt>
          <dd>{{ profile.legalName }}, {{ profile.address }}, {{ profile.city }}</dd>
          <dt>{{ t('Téléphone', 'Phone') }}</dt>
          <dd>{{ profile.phone }}</dd>
          <dt>E-mail</dt>
          <dd>{{ profile.email }}</dd>
          <dt>{{ t('Paiement', 'Payment') }}</dt>
          <dd>
            {{ t('La moitié ou la totalité', 'Half or all of it') }}
            {{
              profile.acceptsTransfer
                ? t('par virement ou à l’agence', 'by bank transfer or at the agency')
                : t('à l’agence', 'at the agency')
            }}{{ t(', la voiture étant gardée', ', the car being kept for') }}
            {{ profile.holdHours }} h. {{ t('Le reste au départ', 'The rest at pick-up') }}
          </dd>
          <dt>{{ t('Annulation', 'Cancellation') }}</dt>
          <dd>
            {{ t("Gratuite jusqu'à", 'Free up to') }} {{ profile.freeCancellationHours }} h
            {{ t('avant le départ, puis', 'before pick-up, then') }}
            {{ format.percent(profile.lateCancellationFeeBp / 10000) }}
            {{ t('du prix sont gardés', 'of the price is kept') }}
          </dd>
          <dt>{{ t('Retard toléré', 'Late return allowed') }}</dt>
          <dd>
            {{ profile.lateToleranceMinutes }} min,
            {{ t('puis un jour de plus est dû', 'then one more day is due') }}
          </dd>
          <dt>{{ t('Carburant manquant', 'Missing fuel') }}</dt>
          <dd>
            {{ format.money(profile.fuelFeeMillimes) }}
            {{ t('par huitième de réservoir', 'per eighth of the tank') }}
          </dd>
        </dl>
        <article>{{ terms() }}</article>
        @if (profile.demo) {
          <p class="fl-quiet">
            {{
              t(
                'Agence de démonstration : ce texte n’a pas de valeur juridique.',
                'Demonstration agency: this text has no legal value.'
              )
            }}
          </p>
        }
      }
    </main>
  `,
  styles: `
    main {
      display: grid;
      gap: 28px;
      max-width: 820px;
      padding: 24px clamp(18px, 4vw, 56px) 72px;
    }
    h1 {
      font-size: clamp(32px, 4.4vw, 56px);
    }
    article {
      padding-top: 24px;
      border-top: 3px dashed var(--fl-line);
      white-space: pre-line;
    }
  `,
})
export default class Terms {
  private readonly i18n = inject(I18n);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly agency = inject(Agency);
  protected readonly terms = computed(() =>
    this.i18n.lang() === 'fr' ? this.agency.profile()?.termsFr : this.agency.profile()?.termsEn,
  );

  constructor() {
    publicPage(() => {
      const agency = this.agency.profile();
      return (
        agency && {
          title: `${this.t('Conditions de location et contact', 'Rental terms and contact')}, ${agency.name} ${agency.city} | Fleetly`,
          description: this.t(
            `Adresse, téléphone, annulation, caution, carburant et conditions générales de ${agency.name} à ${agency.city}.`,
            `Address, phone, cancellation, deposit, fuel and general terms of ${agency.name} in ${agency.city}.`,
          ),
        }
      );
    });
  }
}
