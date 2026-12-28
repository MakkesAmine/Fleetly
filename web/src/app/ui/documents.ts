import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { I18n } from '../core/i18n';
import { Format } from '../core/format';
import type { DocumentLink } from '../core/api.types';

/** Contracts and invoices: the PDF opens in a new tab, its fingerprint proves that it has not changed. */
@Component({
  selector: 'fl-documents',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ul class="fl-lanes tight">
      @for (doc of documents(); track doc.fileId) {
        <li>
          <a class="fl-link" [href]="base() + doc.fileId" target="_blank" rel="noopener"
            >{{ kind(doc.kind) }} {{ doc.number }}</a
          >
          <span class="fl-quiet"
            >{{
              format.shortDay(doc.issuedAt) +
                (doc.totalMillimes === null ? '' : ', ' + format.money(doc.totalMillimes))
            }}
          </span>
          <code [title]="doc.sha256"
            >{{ t('Empreinte', 'Fingerprint') }} {{ doc.sha256.slice(0, 12) }}</code
          >
        </li>
      } @empty {
        <li class="fl-quiet">{{ t('Aucun document pour le moment.', 'No document yet.') }}</li>
      }
    </ul>
  `,
  styles: `
    li {
      display: flex;
      flex-wrap: wrap;
      gap: 4px 16px;
      align-items: baseline;
    }
    code {
      margin-left: auto;
      color: var(--fl-grey);
      font: 500 12.5px var(--fl-text);
      font-variant-numeric: tabular-nums;
    }
  `,
})
export class Documents {
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  readonly documents = input.required<DocumentLink[]>();
  /** Address of the files, up to the last slash. */
  readonly base = input.required<string>();

  protected kind(kind: string): string {
    const words: Record<string, [string, string]> = {
      Contract: ['Contrat', 'Contract'],
      Amendment: ['Avenant', 'Amendment'],
      Invoice: ['Facture', 'Invoice'],
      CreditNote: ['Avoir', 'Credit note'],
    };
    return words[kind] ? this.t(...words[kind]) : kind;
  }
}
