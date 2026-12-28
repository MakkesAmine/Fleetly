import type { ComponentType } from '@angular/cdk/portal';
import { inject, Injectable, Injector } from '@angular/core';
import { MatDialog, MatDialogConfig } from '@angular/material/dialog';
import { firstValueFrom } from 'rxjs';

/**
 * A panel beside the page for work that takes time, a pop-out in the middle for one quick question.
 * The keyboard stays inside, Escape closes it and gives the focus back.
 */
@Injectable({ providedIn: 'root' })
export class Drawer {
  private readonly dialogs = inject(MatDialog);

  /** The injector of the page lets the panel use its services, such as the agency. */
  open = <D, R>(panel: ComponentType<unknown>, data: D, injector: Injector) =>
    this.show<D, R>(panel, data, injector, {
      panelClass: 'fl-drawer',
      width: '540px',
      maxWidth: 'calc(100vw - 28px)',
      height: 'calc(100dvh - 28px)',
      maxHeight: 'calc(100dvh - 28px)',
      position: { top: '14px', right: '14px' },
    });

  pop = <D, R>(panel: ComponentType<unknown>, data: D, injector: Injector, width = 520) =>
    this.show<D, R>(panel, data, injector, {
      panelClass: 'fl-popout',
      width: `${width}px`,
      maxWidth: 'calc(100vw - 28px)',
      maxHeight: 'calc(100dvh - 48px)',
    });

  private show<D, R>(
    panel: ComponentType<unknown>,
    data: D,
    injector: Injector,
    shape: MatDialogConfig,
  ): Promise<R | undefined> {
    const opened = this.dialogs.open<unknown, D, R>(panel, {
      ...shape,
      data,
      injector,
      backdropClass: 'fl-scrim',
      autoFocus: 'dialog',
    });
    return firstValueFrom(opened.afterClosed());
  }
}
