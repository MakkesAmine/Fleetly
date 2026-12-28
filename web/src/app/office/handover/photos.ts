import { inject, Injectable } from '@angular/core';
import { Api } from '../../core/api';
import { Say } from '../../ui/say';
import { Office } from '../office';

/** Photos of the damage, sent as soon as they are taken. */
@Injectable()
export class Photos {
  private readonly api = inject(Api);
  private readonly say = inject(Say);
  private readonly office = inject(Office);

  async send(reservation: string, photo: File): Promise<string | undefined> {
    const body = new FormData();
    body.append('file', photo);
    try {
      return await this.api.post<string>(
        this.office.api(`reservations/${reservation}/photos`),
        body,
      );
    } catch (error) {
      this.say.failed(error);
      return undefined;
    }
  }
}
