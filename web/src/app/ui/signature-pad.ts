import {
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  model,
  signal,
  viewChild,
} from '@angular/core';
import type { SignatureInput } from '../core/api.types';
import { I18n } from '../core/i18n';

// Fewer points than this is a slip of the finger, not a signature.
const ENOUGH = 8;
const EDGE = 12;

/** The customer signs on the screen, or on paper. Not a certified signature, and the page says so. */
@Component({
  selector: 'fl-signature-pad',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <canvas
      #pad
      [class.off]="onPaper()"
      [attr.aria-label]="t('Zone de signature', 'Signature area')"
      role="img"
      (pointerdown)="start($event)"
      (pointermove)="draw($event)"
      (pointerup)="stop()"
      (pointercancel)="stop()"
    ></canvas>
    <div class="fl-row between">
      <label class="fl-check"
        ><input type="checkbox" [checked]="onPaper()" (change)="paper()" /><span>{{
          t('Signé sur papier', 'Signed on paper')
        }}</span></label
      >
      <button type="button" class="fl-link" [disabled]="!points()" (click)="erase()">
        {{ t('Effacer', 'Erase') }}
      </button>
    </div>
  `,
  styles: `
    canvas {
      display: block;
      width: 100%;
      height: 140px;
      border: 1.5px dashed var(--fl-grey);
      border-radius: 14px;
      background: var(--fl-white);
      cursor: crosshair;
      touch-action: none;
    }
    .off {
      opacity: 0.4;
      pointer-events: none;
    }
    .between {
      justify-content: space-between;
      margin-top: 6px;
    }
  `,
})
export class SignaturePad {
  protected readonly t = inject(I18n).t;
  readonly signature = model<SignatureInput | null>(null);

  protected readonly points = signal(0);
  protected readonly onPaper = computed(() => this.signature()?.method === 'Paper');
  private readonly pad = viewChild.required<ElementRef<HTMLCanvasElement>>('pad');
  private drawing = false;
  private box = { left: Infinity, top: Infinity, right: 0, bottom: 0 };

  protected start(event: PointerEvent): void {
    const canvas = this.pad().nativeElement;
    if (!this.points()) this.prepare(canvas);
    canvas.setPointerCapture(event.pointerId);
    this.drawing = true;
    const pen = canvas.getContext('2d')!;
    pen.beginPath();
    pen.moveTo(...this.at(event));
  }

  protected draw(event: PointerEvent): void {
    if (!this.drawing) return;
    const [x, y] = this.at(event);
    const pen = this.pad().nativeElement.getContext('2d')!;
    pen.lineTo(x, y);
    pen.stroke();
    this.box = {
      left: Math.min(this.box.left, x),
      top: Math.min(this.box.top, y),
      right: Math.max(this.box.right, x),
      bottom: Math.max(this.box.bottom, y),
    };
    this.points.update((count) => count + 1);
  }

  protected stop(): void {
    if (!this.drawing) return;
    this.drawing = false;
    if (this.points() >= ENOUGH) this.signature.set({ method: 'Screen', pngBase64: this.image() });
  }

  protected erase(): void {
    this.prepare(this.pad().nativeElement);
    this.points.set(0);
    this.box = { left: Infinity, top: Infinity, right: 0, bottom: 0 };
    this.signature.set(null);
  }

  protected paper(): void {
    const paper = !this.onPaper();
    this.erase();
    this.signature.set(paper ? { method: 'Paper', pngBase64: null } : null);
  }

  private prepare(canvas: HTMLCanvasElement): void {
    [canvas.width, canvas.height] = [canvas.clientWidth * 2, canvas.clientHeight * 2];
    const pen = canvas.getContext('2d')!;
    pen.scale(2, 2);
    pen.lineWidth = 2.6;
    pen.lineCap = pen.lineJoin = 'round';
    pen.strokeStyle = '#0b3b46';
  }

  private at(event: PointerEvent): [number, number] {
    const box = this.pad().nativeElement.getBoundingClientRect();
    return [event.clientX - box.left, event.clientY - box.top];
  }

  /** Only the drawn part, without the empty paper around it: it is printed larger on the contract. */
  private image(): string {
    const source = this.pad().nativeElement;
    const left = Math.max(0, this.box.left - EDGE) * 2;
    const top = Math.max(0, this.box.top - EDGE) * 2;
    const width = Math.min(source.width, (this.box.right + EDGE) * 2) - left;
    const height = Math.min(source.height, (this.box.bottom + EDGE) * 2) - top;
    const target = document.createElement('canvas');
    const scale = Math.min(1, 600 / width);
    [target.width, target.height] = [Math.round(width * scale), Math.round(height * scale)];
    target
      .getContext('2d')!
      .drawImage(source, left, top, width, height, 0, 0, target.width, target.height);
    return target.toDataURL('image/png').split(',')[1];
  }
}
