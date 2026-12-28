import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { BookingBar, BookingState } from './booking-bar';

@Component({
  imports: [BookingBar],
  template: `<fl-booking-bar [state]="state()">Amira B.</fl-booking-bar>`,
})
class Host {
  readonly state = signal<BookingState>('booked');
}

describe('BookingBar', () => {
  beforeEach(() => localStorage.setItem('fleetly.lang', 'fr'));

  it.each([
    ['booked', 'Réservée'],
    ['out', 'Chez le client'],
    ['returned', 'Rendue'],
    ['workshop', "À l'atelier"],
    ['breakdown', 'En panne'],
  ] as const)('says the state %s in words, not only in colour', async (state, words) => {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.state.set(state);
    await fixture.whenStable();

    const bar = (fixture.nativeElement as HTMLElement).querySelector('fl-booking-bar')!;
    expect(bar.getAttribute('data-state')).toBe(state);
    expect(bar.textContent?.trim()).toBe(`${words}, Amira B.`);
  });
});
