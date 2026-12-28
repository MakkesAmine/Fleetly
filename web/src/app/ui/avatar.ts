import { ChangeDetectionStrategy, Component, computed, input, linkedSignal } from '@angular/core';

/** The photo of a person, or the first letters of their name. */
@Component({
  selector: 'fl-avatar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (shown(); as address) {
      <img [src]="address" alt="" (error)="shown.set(null)" />
    } @else {
      <span aria-hidden="true">{{ letters() }}</span>
    }
  `,
  styles: `
    :host {
      display: grid;
      flex: none;
      place-items: center;
      width: var(--size, 42px);
      height: var(--size, 42px);
      overflow: hidden;
      border-radius: 50%;
      background: linear-gradient(150deg, var(--fl-azure) 20%, #7fd0f7);
      color: #06303a;
    }
    img {
      width: 100%;
      height: 100%;
      object-fit: cover;
    }
    span {
      font: 760 calc(var(--size, 42px) * 0.4) / 1 var(--fl-display);
      font-stretch: 84%;
    }
  `,
})
export class Avatar {
  readonly name = input.required<string>();
  readonly src = input<string | null>(null);
  protected readonly shown = linkedSignal(() => this.src());
  protected readonly letters = computed(() => {
    const words = this.name()
      .split(/[\s-]+/)
      .filter((word) => /^\p{L}/u.test(word));
    return [words[0], words.length > 1 ? words.at(-1) : '']
      .map((word) => word?.[0]?.toUpperCase() ?? '')
      .join('');
  });
}
