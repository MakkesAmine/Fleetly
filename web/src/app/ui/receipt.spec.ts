import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Receipt } from './receipt';

describe('Receipt', () => {
  let fixture: ComponentFixture<Receipt>;
  const page = () => fixture.nativeElement as HTMLElement;
  const chip = (name: string) =>
    [...page().querySelectorAll<HTMLButtonElement>('button')].find(
      (button) => button.textContent!.trim() === name,
    )!;

  beforeEach(async () => {
    localStorage.setItem('fleetly.lang', 'fr');
    fixture = TestBed.createComponent(Receipt);
    fixture.componentRef.setInput('due', 245_500);
    await fixture.whenStable();
  });

  it('writes nothing until the box is ticked', async () => {
    expect(fixture.componentInstance.payment()).toBeNull();
    expect(page().querySelector('button')).toBeNull();

    page().querySelector<HTMLInputElement>('input[type=checkbox]')!.click();
    await fixture.whenStable();
    expect(fixture.componentInstance.payment()).toEqual({
      amountMillimes: 245_500,
      method: 'Cash',
      reference: '',
    });
  });

  it('proposes what the customer was going to pay, not the whole price', async () => {
    fixture.componentRef.setInput('expected', 123_000);
    fixture.componentRef.setInput('always', true);
    await fixture.whenStable();
    expect(fixture.componentInstance.payment()!.amountMillimes).toBe(123_000);
  });

  it('follows the amount due, and keeps no reference for cash', async () => {
    fixture.componentRef.setInput('always', true);
    fixture.componentRef.setInput('first', 'BankTransfer');
    fixture.componentRef.setInput('known', 'VIR 12');
    fixture.componentRef.setInput('due', 90_000);
    await fixture.whenStable();
    expect(fixture.componentInstance.payment()).toEqual({
      amountMillimes: 90_000,
      method: 'BankTransfer',
      reference: 'VIR 12',
    });

    chip('Espèces').click();
    await fixture.whenStable();
    expect(fixture.componentInstance.payment()!.reference).toBe('');
  });
});
