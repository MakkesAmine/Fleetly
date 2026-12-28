import { inputBinding, signal, twoWayBinding } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { AffectedReservation, Resolution } from '../../core/api.types';
import { Affected } from './affected';

const car = (vehicleId: string) => ({
  vehicleId,
  name: `Citadine ${vehicleId}`,
  className: 'Citadine',
  gearbox: 'Manual',
});
const stay = (id: string, startsAt: string, endsAt: string, proposedVehicleId: string | null) =>
  ({
    reservation: { id, customerName: id, className: 'Citadine', startsAt, endsAt },
    options: [car('204'), car('231')],
    proposedVehicleId,
  }) as unknown as AffectedReservation;

async function show(...affected: AffectedReservation[]) {
  localStorage.setItem('fleetly.lang', 'fr');
  const resolutions = signal<Resolution[]>([]);
  const fixture = TestBed.createComponent(Affected, {
    bindings: [inputBinding('affected', () => affected), twoWayBinding('resolutions', resolutions)],
  });
  await fixture.whenStable();
  const choose = async (index: number, value: string) => {
    const field: HTMLSelectElement = fixture.nativeElement.querySelectorAll('select')[index];
    field.value = value;
    field.dispatchEvent(new Event('change'));
    await fixture.whenStable();
  };
  return { fixture, resolutions, choose };
}

describe('Affected', () => {
  const amira = stay('amira', '2027-01-15T08:00:00Z', '2027-01-18T08:00:00Z', '204');
  const paul = stay('paul', '2027-01-17T08:00:00Z', '2027-01-20T08:00:00Z', '231');

  it('starts from the cars proposed by the server', async () => {
    const { fixture, resolutions } = await show(amira, paul);
    expect(resolutions()).toEqual([
      { reservationId: 'amira', vehicleId: '204' },
      { reservationId: 'paul', vehicleId: '231' },
    ]);
    expect(fixture.componentInstance.twice()).toBe('');
  });

  it('never promises a car to a customer who is refunded', async () => {
    const nobody = stay('nobody', '2027-01-15T08:00:00Z', '2027-01-18T08:00:00Z', null);
    const { fixture, choose } = await show(paul, nobody);
    const { moved, refunded } = fixture.componentInstance;
    expect([moved(), refunded()]).toEqual([1, 1]);

    await choose(0, '');
    expect([moved(), refunded()]).toEqual([0, 2]);
    expect(fixture.nativeElement.textContent).toContain('2 clients perdent leur réservation');
    expect(fixture.nativeElement.textContent).not.toContain('de voiture');
  });

  it('refuses one car for two customers on the same dates', async () => {
    const { fixture, choose } = await show(amira, paul);
    await choose(1, '204');
    expect(fixture.nativeElement.textContent).toContain(
      'Citadine 204 ne peut pas servir deux clients aux mêmes dates',
    );
  });

  it('accepts one car for two customers who follow each other, and a refund', async () => {
    const later = stay('later', '2027-01-19T08:00:00Z', '2027-01-20T08:00:00Z', '204');
    const { fixture, resolutions, choose } = await show(amira, later);
    expect(fixture.componentInstance.twice()).toBe('');

    await choose(1, '');
    expect(resolutions()[1]).toEqual({ reservationId: 'later', vehicleId: null });
  });
});
