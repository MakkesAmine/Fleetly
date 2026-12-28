import { computed, inject, Injectable } from '@angular/core';
import { Session } from '../core/session';
import { Agency } from '../storefront/agency';

/** The agency where this person is working now, and the address of its data. */
@Injectable()
export class Office {
  private readonly session = inject(Session);
  readonly agency = inject(Agency);
  readonly slug = this.agency.slug;
  readonly admin = computed(() => this.session.memberOf(this.slug())?.role === 'Admin');

  readonly api = (path: string) => `/api/office/${this.slug()}/${path}`;
  readonly page = (...path: string[]) => ['/office', this.slug(), ...path];
}
