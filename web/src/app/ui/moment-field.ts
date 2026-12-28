import { ChangeDetectionStrategy, Component, computed, inject, input, model } from '@angular/core';
import { Format } from '../core/format';
import { localDay, localHour, toInstant } from '../core/zoned';

/** A day and an hour of the agency. The value is an instant, as the API speaks. */
@Component({
  selector: 'fl-moment-field',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <label class="fl-label">
      {{ label() }}
      <input
        #box
        class="fl-input"
        type="datetime-local"
        [value]="text()"
        (change)="read(box.value)"
      />
    </label>
  `,
})
export class MomentField {
  private readonly zone = inject(Format).zone;
  readonly label = input.required<string>();
  readonly value = model.required<string>();
  protected readonly text = computed(
    () => `${localDay(this.value(), this.zone())}T${localHour(this.value(), this.zone())}`,
  );

  protected read(text: string): void {
    if (text) this.value.set(toInstant(text.slice(0, 10), text.slice(11, 16), this.zone()));
  }
}
