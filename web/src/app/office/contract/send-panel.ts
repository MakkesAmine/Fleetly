import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogClose } from '@angular/material/dialog';
import { Api } from '../../core/api';
import type { ContractLinkCreated, OfficeReservationDetail } from '../../core/api.types';
import { explain } from '../../core/errors';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { chatLink } from '../../core/whatsapp';
import { Icon } from '../../ui/icon';
import { carOf, PanelFrame } from '../../ui/panel-frame';
import { Office } from '../office';

/** A link to the contract, for this customer only. It leaves by e-mail, and the employee can add WhatsApp. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Icon, MatButton, MatDialogClose, PanelFrame],
  template: `
    <fl-panel-frame [heading]="t('Envoyer le contrat', 'Send the contract')" [car]="car">
      @if (link(); as address) {
        <p>
          {{ t('E-mail en route vers', 'Email on its way to') }}
          <strong>{{ customer.email }}</strong>.
          {{
            t(
              'Le lien s’ouvre sans mot de passe, jusqu’au',
              'The link opens without a password, until'
            )
          }}
          {{ format.shortDay(until()) }}.
        </p>
        <p class="address">{{ address }}</p>
        <div class="ways">
          <button type="button" (click)="copy(address)">
            <fl-icon [name]="copied() ? 'check' : 'copy'" />{{
              copied() ? t('Copié', 'Copied') : t('Copier le lien', 'Copy the link')
            }}
          </button>
          <a [href]="chat()" target="_blank" rel="noopener"
            ><fl-icon name="chat" />{{ t('Envoyer sur WhatsApp', 'Send on WhatsApp') }}</a
          >
        </div>
        <p class="fl-quiet">
          {{
            t(
              'Le client connecté le trouve aussi dans sa réservation.',
              'A signed-in customer also finds it in their reservation.'
            )
          }}
        </p>
        @if (local) {
          <p class="fl-notice">
            {{
              t(
                'L’application tourne sur cet ordinateur : le lien ne s’ouvre que d’ici, tant qu’elle n’est pas en ligne.',
                'The application runs on this computer: the link opens only from here, until it is online.'
              )
            }}
          </p>
        }
      } @else {
        <p>
          {{
            t(
              'Le client lit son contrat avant de venir : dates, prix, caution, conditions. Il le signe à l’agence.',
              'The customer reads the contract before coming: dates, price, deposit, terms. They sign it at the agency.'
            )
          }}
        </p>
        @if (detail.contract?.link; as before) {
          <p class="fl-notice">
            {{
              before.openedAt
                ? t('Un lien a déjà été ouvert le', 'A link was already opened on') +
                  ' ' +
                  format.moment(before.openedAt)
                : t('Un lien a déjà été envoyé', 'A link was already sent')
            }}.
            {{ t('En envoyer un autre ferme le précédent.', 'A new one closes the previous one.') }}
          </p>
        }
      }
      @if (refusal()) {
        <p class="fl-error" role="alert">{{ refusal() }}</p>
      }
      <ng-container ngProjectAs="[foot]">
        @if (!link()) {
          <button matButton="filled" [disabled]="busy()" (click)="create()">
            {{ t('Envoyer au client', 'Send to the customer') }}
          </button>
        }
        <button matButton mat-dialog-close>
          {{ link() ? t('Terminé', 'Done') : t('Revenir', 'Go back') }}
        </button>
      </ng-container>
    </fl-panel-frame>
  `,
  styles: `
    .address {
      padding: 11px 14px;
      border-radius: 12px;
      background: var(--fl-limewash);
      font-size: 14.5px;
      overflow-wrap: anywhere;
    }
    .ways {
      display: grid;
      grid-template-columns: repeat(2, 1fr);
      gap: 10px;
    }
    .ways > * {
      display: grid;
      gap: 7px;
      justify-items: center;
      padding: 16px 8px 13px;
      border: 0;
      border-radius: 18px;
      background: var(--fl-azure-light);
      color: inherit;
      font: 620 15px/1.25 var(--fl-text);
      text-align: center;
      text-decoration: none;
      cursor: pointer;
      transition:
        background 0.2s,
        translate 0.2s var(--fl-soft);
    }
    .ways > :hover {
      background: #bfe5f8;
      translate: 0 -2px;
    }
    fl-icon {
      width: 28px;
      height: 28px;
    }
  `,
})
export class SendPanel {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly office = inject(Office);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly detail = inject<OfficeReservationDetail>(MAT_DIALOG_DATA);
  protected readonly customer = this.detail.customer;
  protected readonly car = carOf(this.detail.reservation);
  protected readonly local = /^(localhost|127\.|\[::1\])/.test(location.hostname);

  protected readonly link = signal('');
  protected readonly until = signal('');
  protected readonly busy = signal(false);
  protected readonly copied = signal(false);
  protected readonly refusal = signal('');

  private readonly words = computed(() => {
    const { startsAt } = this.detail.reservation;
    const agency = this.office.agency.profile()?.name ?? '';
    return this.t(
      `Bonjour ${this.customer.fullName}, voici votre contrat de location chez ${agency}, départ ${this.format.moment(startsAt)} : ${this.link()}`,
      `Hello ${this.customer.fullName}, here is your rental contract with ${agency}, pick-up ${this.format.moment(startsAt)}: ${this.link()}`,
    );
  });
  protected readonly chat = computed(() => chatLink(this.customer.phone, this.words()));

  protected async create(): Promise<void> {
    this.busy.set(true);
    try {
      const { path, expiresAt } = await this.api.post<ContractLinkCreated>(
        this.office.api(`reservations/${this.detail.reservation.id}/contract/link`),
      );
      this.link.set(new URL(path, location.origin).href);
      this.until.set(expiresAt);
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
    } finally {
      this.busy.set(false);
    }
  }

  protected async copy(address: string): Promise<void> {
    await navigator.clipboard.writeText(address);
    this.copied.set(true);
    setTimeout(() => this.copied.set(false), 2500);
  }
}
