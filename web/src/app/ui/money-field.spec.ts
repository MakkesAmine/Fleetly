import { inputBinding, signal, twoWayBinding } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MoneyField } from './money-field';

describe('MoneyField', () => {
  it('keeps whole millimes, between zero and the limit', async () => {
    const millimes = signal(0);
    const fixture = TestBed.createComponent(MoneyField, {
      bindings: [
        inputBinding('label', () => 'Caution'),
        inputBinding('max', () => 500_000),
        twoWayBinding('millimes', millimes),
      ],
    });
    await fixture.whenStable();
    const box: HTMLInputElement = fixture.nativeElement.querySelector('input');
    const type = (text: string) => {
      box.value = text;
      box.dispatchEvent(new Event('input'));
      return millimes();
    };

    expect(type('1.005')).toBe(1005); // 1.005 * 1000 is 1004.9999999999999 in floating point
    expect(type('-3')).toBe(0);
    expect(type('9999')).toBe(500_000);
    expect(type('')).toBe(0);
  });
});
