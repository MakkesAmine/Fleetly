import { inject, Injectable } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';
import { explain } from '../core/errors';
import { I18n } from '../core/i18n';

/** Short messages at the bottom of the screen, read aloud by screen readers. */
@Injectable({ providedIn: 'root' })
export class Say {
  private readonly bar = inject(MatSnackBar);
  private readonly i18n = inject(I18n);

  done(message: string, action?: { label: string; run: () => void }): void {
    const shown = this.bar.open(message, action?.label, { duration: action ? 11_000 : 5000 });
    if (action) shown.onAction().subscribe(action.run);
  }

  failed(error: unknown): void {
    this.bar.open(explain(error, this.i18n), undefined, {
      duration: 9000,
      panelClass: 'fl-snack-failed',
      politeness: 'assertive',
    });
  }

  /** Runs an action of the page: what fails is explained, what works is confirmed. Tells whether it worked. */
  async after(work: Promise<unknown>, message?: string): Promise<boolean> {
    try {
      await work;
      if (message) this.done(message);
      return true;
    } catch (error) {
      this.failed(error);
      return false;
    }
  }
}
