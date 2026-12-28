import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  Injector,
  input,
  linkedSignal,
  signal,
} from '@angular/core';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, kept } from '../../core/api';
import type {
  CarEquipment,
  ContractFillRequest,
  ContractFormInput,
  IdentityDocumentKind,
  OfficeReservationDetail,
} from '../../core/api.types';
import { explain } from '../../core/errors';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { keysOf, Labels } from '../../core/labels';
import { pageTitle } from '../../core/page-title';
import { printPdf } from '../../core/print';
import { Drawer } from '../../ui/drawer';
import { Icon } from '../../ui/icon';
import { Say } from '../../ui/say';
import { Documents } from '../../ui/documents';
import { ContractPaper } from '../handover/contract-paper';
import { Office } from '../office';
import { SendPanel } from './send-panel';

interface Sheet {
  phone: string;
  address: string;
  city: string;
  drivers: Record<string, { kind: IdentityDocumentKind; number: string }>;
  form: ContractFormInput;
}

/** The contract is prepared before the customer comes: filled in on the left, read on the right as it will be printed. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ContractPaper, Documents, Icon, MatButton, RouterLink],
  templateUrl: './contract.html',
  styleUrl: './contract.scss',
})
export default class Contract {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly say = inject(Say);
  private readonly drawer = inject(Drawer);
  private readonly injector = inject(Injector);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly office = inject(Office);
  protected readonly keys = keysOf;
  readonly id = input.required<string>();

  private readonly url = (path = '') => this.office.api(`reservations/${this.id()}${path}`);
  protected readonly resource = httpResource<OfficeReservationDetail>(() =>
    this.office.slug() ? this.url() : undefined,
  );
  protected readonly detail = kept(this.resource);

  private readonly known = computed<Sheet | undefined>(() => {
    const detail = this.detail();
    if (!detail?.contract) return undefined;
    const { phone, address, city } = detail.customer;
    const drivers = detail.drivers.map(({ id, document }) => [
      id,
      { kind: document?.kind ?? 'NationalId', number: document?.number ?? '' },
    ]);
    return {
      phone,
      address,
      city,
      drivers: Object.fromEntries(drivers),
      form: detail.contract.form,
    };
  });

  /** What the employee is typing. It starts from what is known, and starts again after each save. */
  protected readonly sheet = linkedSignal<Sheet | undefined>(() => this.known());
  /** The first time, what the page proposes is not saved yet either. */
  protected readonly unsaved = computed(
    () =>
      !this.detail()?.contract?.filled ||
      JSON.stringify(this.sheet()) !== JSON.stringify(this.known()),
  );

  /** The same reservation, with what is on the screen: the paper follows the keyboard. */
  protected readonly draft = computed<OfficeReservationDetail | undefined>(() => {
    const [detail, sheet] = [this.detail(), this.sheet()];
    if (!detail?.contract || !sheet) return undefined;
    return {
      ...detail,
      customer: {
        ...detail.customer,
        phone: sheet.phone,
        address: sheet.address,
        city: sheet.city,
      },
      drivers: detail.drivers.map((driver) => ({
        ...driver,
        document: sheet.drivers[driver.id]?.number ? sheet.drivers[driver.id] : null,
      })),
      contract: { ...detail.contract, form: sheet.form },
    };
  });
  protected readonly missing = computed(() => {
    const sheet = this.sheet();
    if (!sheet) return '';
    if (!sheet.phone.trim() || !sheet.address.trim() || !sheet.city.trim())
      return this.t('Il manque les coordonnées du client.', 'The customer’s details are missing.');
    if (Object.values(sheet.drivers).some((document) => !document.number.trim()))
      return this.t(
        'Il manque la pièce d’identité d’un conducteur.',
        'The identity document of a driver is missing.',
      );
    if (sheet.form.pickupPlace.trim().length < 2 || sheet.form.returnPlace.trim().length < 2)
      return this.t(
        'Il manque le lieu de départ ou de retour.',
        'The pick-up or return place is missing.',
      );
    return '';
  });

  protected readonly busy = signal(false);
  protected readonly refusal = signal('');

  constructor() {
    pageTitle(() => this.t('Contrat', 'Contract'));
  }

  protected put = (part: Partial<Sheet>) => this.sheet.update((sheet) => ({ ...sheet!, ...part }));
  protected fill = (part: Partial<ContractFormInput>) =>
    this.sheet.update((sheet) => ({ ...sheet!, form: { ...sheet!.form, ...part } }));
  protected identify = (
    driver: string,
    part: Partial<{ kind: IdentityDocumentKind; number: string }>,
  ) =>
    this.sheet.update((sheet) => ({
      ...sheet!,
      drivers: { ...sheet!.drivers, [driver]: { ...sheet!.drivers[driver], ...part } },
    }));
  protected tick(item: CarEquipment): void {
    const equipment = this.sheet()!.form.equipment;
    this.fill({
      equipment: equipment.includes(item)
        ? equipment.filter((other) => other !== item)
        : [...equipment, item],
    });
  }

  protected async save(quiet = false): Promise<boolean> {
    const sheet = this.sheet()!;
    const request: ContractFillRequest = {
      phone: sheet.phone.trim(),
      address: sheet.address.trim(),
      city: sheet.city.trim(),
      drivers: Object.entries(sheet.drivers).map(([driverId, document]) => ({
        driverId,
        document: { kind: document.kind, number: document.number.trim() },
      })),
      form: sheet.form,
    };
    this.refusal.set('');
    // The server refuses it too; said here, it costs no round trip
    if (
      request.drivers.some(
        ({ document: { kind, number } }) => kind === 'NationalId' && !/^\d{8}$/.test(number),
      )
    ) {
      this.refusal.set(
        this.t(
          'Une carte d’identité tunisienne porte 8 chiffres.',
          'A Tunisian identity card has 8 digits.',
        ),
      );
      return false;
    }
    this.busy.set(true);
    try {
      const detail = await this.api.put<OfficeReservationDetail>(this.url('/contract'), request);
      this.resource.set(detail);
      if (!quiet) this.say.done(this.t('Contrat enregistré.', 'Contract saved.'));
      return true;
    } catch (error) {
      this.refusal.set(explain(error, this.i18n));
      return false;
    } finally {
      this.busy.set(false);
    }
  }

  /** What is printed or sent is always what is on the screen. */
  private ready = async () => this.signed() || !this.unsaved() || (await this.save(true));
  protected readonly signed = computed(() => this.detail()?.contract?.status !== 'Draft');
  protected readonly file = computed(() => this.url('/contract/file'));

  protected async print(): Promise<void> {
    if (await this.ready()) printPdf(this.file());
  }

  protected async send(): Promise<void> {
    if (!(await this.ready())) return;
    await this.drawer.pop(SendPanel, this.detail()!, this.injector, 560);
    this.resource.reload();
  }
}
