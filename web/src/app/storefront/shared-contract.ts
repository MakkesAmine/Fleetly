import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { DomSanitizer } from '@angular/platform-browser';
import { kept } from '../core/api';
import type { SharedContract as Shared } from '../core/api.types';
import { Format } from '../core/format';
import { I18n } from '../core/i18n';
import { pageTitle } from '../core/page-title';
import { printPdf } from '../core/print';
import { CarPhoto } from '../ui/car-photo';
import { Icon } from '../ui/icon';
import { Plate } from '../ui/plate';
import { Agency } from './agency';
import { AgencyHeader } from './agency-header';

/** What the customer sees when they open the link: the essentials first, then the whole contract. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AgencyHeader, CarPhoto, Icon, MatButton, Plate],
  template: `
    <fl-agency-header />
    <main>
      @if (contract(); as c) {
        <section class="fl-sheet">
          <fl-car-photo
            [photo]="c.car.photoKey"
            [body]="c.car.body"
            [paint]="c.car.paint"
            sizes="(max-width: 900px) 92vw, 420px"
            eager
          />
          <div>
            <p class="fl-state" [attr.data-state]="c.status === 'Draft' ? 'Pending' : 'Confirmed'">
              {{
                c.status === 'Draft'
                  ? t('À signer à l’agence', 'To sign at the agency')
                  : t('Signé', 'Signed') + ' ' + (c.number ?? '')
              }}
            </p>
            <h1>{{ t('Votre contrat', 'Your contract') }}</h1>
            <p>{{ c.driverName }}, {{ t('réservation', 'reservation') }} {{ c.reservationCode }}</p>
            <dl class="fl-facts">
              <dt>{{ t('Voiture', 'Car') }}</dt>
              <dd>
                {{ c.car.name }}
                @if (c.car.plate) {
                  <fl-plate [plate]="c.car.plate" />
                }
              </dd>
              <dt>{{ t('Départ', 'Pick-up') }}</dt>
              <dd>{{ format.moment(c.startsAt) }}, {{ c.pickupPlace }}</dd>
              <dt>{{ t('Retour', 'Return') }}</dt>
              <dd>{{ format.moment(c.endsAt) }}, {{ c.returnPlace }}</dd>
              <dt>{{ t('Prix, taxes comprises', 'Price, taxes included') }}</dt>
              <dd>{{ format.money(c.totalMillimes) }}</dd>
              <dt>{{ t('Caution', 'Deposit') }}</dt>
              <dd>{{ format.money(c.depositMillimes) }}</dd>
            </dl>
            <div class="fl-row">
              <a matButton="filled" [href]="file()" target="_blank" rel="noopener">{{
                t('Ouvrir le PDF', 'Open the PDF')
              }}</a>
              <button matButton="outlined" (click)="print()">
                <fl-icon name="print" />{{ t('Imprimer', 'Print') }}
              </button>
            </div>
            <p class="fl-quiet">
              {{ t('Une question ?', 'A question?') }} {{ c.agencyName }}, {{ c.agencyPhone }},
              {{ c.agencyEmail }}. {{ t('Ce lien s’ouvre jusqu’au', 'This link opens until') }}
              {{ format.shortDay(c.expiresAt) }}.
            </p>
          </div>
        </section>
        <iframe [src]="page()" [title]="t('Contrat, en PDF', 'Contract, as a PDF')"></iframe>
      } @else if (resource.error()) {
        <h1>{{ t('Ce lien ne s’ouvre plus', 'This link no longer opens') }}</h1>
        <p>
          {{
            t(
              'Il a expiré, ou l’agence en a envoyé un plus récent.',
              'It has expired, or the agency has sent a newer one.'
            )
          }}
          @if (agency.profile(); as profile) {
            {{ t('Demandez-le à', 'Ask') }} {{ profile.name }}, {{ profile.phone }}.
          }
        </p>
      } @else {
        <div class="fl-loading"></div>
      }
    </main>
  `,
  styles: `
    main {
      display: grid;
      gap: 20px;
      padding: 14px clamp(18px, 4vw, 56px) 64px;
    }
    section {
      display: grid;
      grid-template-columns: minmax(0, 420px) minmax(0, 1fr);
      gap: 20px clamp(24px, 4vw, 60px);
      align-items: center;
    }
    h1 {
      margin: 8px 0 4px;
      font-size: clamp(32px, 4.4vw, 56px);
    }
    dl {
      margin: 18px 0;
    }
    section .fl-quiet {
      margin-top: 14px;
      font-size: 15px;
    }
    iframe {
      width: 100%;
      height: min(1100px, 92vh);
      border: 0;
      border-radius: 20px;
      background: var(--fl-white);
      box-shadow: var(--fl-pane-edge), var(--fl-pane-shade);
    }
    @media (max-width: 900px) {
      section {
        grid-template-columns: minmax(0, 1fr);
      }
      iframe {
        display: none;
      }
    }
  `,
})
export default class SharedContract {
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  protected readonly agency = inject(Agency);
  readonly secret = input.required<string>();

  private readonly url = computed(
    () =>
      `/api/agencies/${encodeURIComponent(this.agency.slug())}/contracts/${encodeURIComponent(this.secret())}`,
  );
  protected readonly resource = httpResource<Shared>(() =>
    this.agency.slug() ? this.url() : undefined,
  );
  protected readonly contract = kept(this.resource);
  protected readonly file = computed(() => `${this.url()}/file`);

  /** The address is built here, on this site, and its variable parts are encoded: it can go into a frame. */
  private readonly trust = inject(DomSanitizer);
  protected readonly page = computed(() => this.trust.bypassSecurityTrustResourceUrl(this.file()));

  constructor() {
    pageTitle(() => this.t('Votre contrat', 'Your contract'));
  }

  protected print = () => printPdf(this.file());
}
