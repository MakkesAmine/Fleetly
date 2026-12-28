import { ChangeDetectionStrategy, Component, inject, Injectable, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import {
  MAT_DIALOG_DATA,
  MatDialog,
  MatDialogActions,
  MatDialogClose,
  MatDialogContent,
  MatDialogRef,
  MatDialogTitle,
} from '@angular/material/dialog';
import { firstValueFrom } from 'rxjs';
import { I18n } from '../core/i18n';

export interface Question {
  title: string;
  text: string;
  yes: string;
  /** Asks for a sentence as well, at least 3 letters: it goes into the journal. */
  reason?: string;
  serious?: boolean;
}

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButton, MatDialogActions, MatDialogClose, MatDialogContent, MatDialogTitle],
  template: `
    <h2 mat-dialog-title>{{ question.title }}</h2>
    <mat-dialog-content>
      <p>{{ question.text }}</p>
      @if (question.reason) {
        <label class="fl-label"
          >{{ question.reason }}
          <input
            class="fl-input"
            type="text"
            maxlength="200"
            #reason
            (input)="reason_.set(reason.value.trim())"
          />
        </label>
      }
    </mat-dialog-content>
    <mat-dialog-actions>
      <button matButton mat-dialog-close>{{ t('Revenir', 'Go back') }}</button>
      <button
        matButton="filled"
        [class.fl-stop-button]="question.serious"
        [disabled]="question.reason && reason_().length < 3"
        (click)="dialog.close(reason_() || 'yes')"
      >
        {{ question.yes }}
      </button>
    </mat-dialog-actions>
  `,
})
class AskDialog {
  protected readonly question = inject<Question>(MAT_DIALOG_DATA);
  protected readonly dialog = inject<MatDialogRef<AskDialog, string>>(MatDialogRef);
  protected readonly t = inject(I18n).t;
  protected readonly reason_ = signal('');
}

/** Before something that cannot be undone. Gives the reason typed, "yes", or undefined when the person goes back. */
@Injectable({ providedIn: 'root' })
export class Ask {
  private readonly dialogs = inject(MatDialog);

  confirm = (question: Question): Promise<string | undefined> =>
    firstValueFrom(
      this.dialogs
        .open<AskDialog, Question, string>(AskDialog, {
          data: question,
          width: '460px',
          panelClass: 'fl-popout',
          backdropClass: 'fl-scrim',
        })
        .afterClosed(),
    );
}
