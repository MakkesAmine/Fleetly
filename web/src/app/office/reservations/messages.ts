import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import type { MessageStatus, OfficeMessage } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { chatLink } from '../../core/whatsapp';
import { Icon } from '../../ui/icon';

/** What the customer was told, how it travelled, and the same words ready for WhatsApp. */
@Component({
  selector: 'fl-messages',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Icon],
  template: `
    <ul class="fl-lanes tight">
      @for (message of messages(); track message.id) {
        <li>
          <details>
            <summary>
              <strong>{{ labels.notice(message.kind) }}</strong>
              <span class="fl-quiet">{{ format.moment(message.at) }}</span>
            </summary>
            <p>{{ message.text }}</p>
          </details>
          <p class="ways">
            @if (message.emailStatus; as status) {
              <span [class.bad]="status === 'Failed'"
                ><fl-icon name="mail" />E-mail {{ word(status) }}</span
              >
            }
            @if (message.whatsappStatus; as status) {
              <span [class.bad]="status === 'Failed'"
                ><fl-icon name="chat" />WhatsApp {{ word(status) }}</span
              >
            }
            @if (message.whatsappStatus !== 'Sent' && message.whatsappStatus !== 'Waiting') {
              <a
                class="fl-link"
                [href]="link(phone(), message.text)"
                target="_blank"
                rel="noopener"
                >{{ t('Envoyer sur WhatsApp', 'Send on WhatsApp') }}</a
              >
            }
          </p>
        </li>
      }
    </ul>
  `,
  styles: `
    summary {
      cursor: pointer;
    }
    summary strong {
      margin-right: 10px;
    }
    details p {
      margin: 8px 0 4px;
      padding: 12px 15px;
      border-radius: 4px 16px 16px 16px;
      background: var(--fl-azure-light);
      overflow-wrap: anywhere;
    }
    .ways {
      display: flex;
      flex-wrap: wrap;
      gap: 4px 18px;
      align-items: center;
      margin-top: 4px;
      font-size: 14.5px;
    }
    .ways span {
      display: inline-flex;
      gap: 6px;
      align-items: center;
      color: #41545c;
    }
    .ways .bad {
      color: var(--fl-stop);
      font-weight: 600;
    }
    fl-icon {
      width: 18px;
      height: 18px;
    }
  `,
})
export class Messages {
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly link = chatLink;
  readonly messages = input.required<OfficeMessage[]>();
  readonly phone = input.required<string>();
  protected readonly word = (status: MessageStatus) => (status ? this.labels.delivery(status) : '');
}
