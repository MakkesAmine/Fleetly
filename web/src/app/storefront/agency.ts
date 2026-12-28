import { httpResource } from '@angular/common/http';
import { effect, inject, Injectable, signal } from '@angular/core';
import type { AgencyProfile } from '../core/api.types';
import { kept } from '../core/api';
import { Format } from '../core/format';

/** The agency of the page: its name, its hours, its rules. One per storefront or office. */
@Injectable()
export class Agency {
  private readonly format = inject(Format);
  readonly slug = signal('');
  readonly resource = httpResource<AgencyProfile>(() =>
    this.slug() ? `/api/agencies/${this.slug()}` : undefined,
  );
  readonly profile = kept(this.resource);

  constructor() {
    effect(() => {
      const profile = this.profile();
      if (profile) this.format.zone.set(profile.timeZone);
    });
  }
}
