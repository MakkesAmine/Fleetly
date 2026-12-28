import { inputBinding, twoWayBinding, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { MarkInput } from '../core/api.types';
import { CarPlan, zoneAt } from './car-plan';

describe('CarPlan', () => {
  it('finds the part of the car under a point of the drawing', () => {
    expect(zoneAt(352, 44)).toBe('FrontLeft');
    expect(zoneAt(195, 95)).toBe('Roof');
    expect(zoneAt(62, 146)).toBe('RearRight');
  });

  it('adds a mark without the mouse, then takes it back', async () => {
    localStorage.setItem('fleetly.lang', 'fr');
    const marks = signal<MarkInput[]>([]);
    const fixture = TestBed.createComponent(CarPlan, {
      bindings: [inputBinding('paint', () => '#58b7a6'), twoWayBinding('marks', marks)],
    });
    await fixture.whenStable();
    const page: HTMLElement = fixture.nativeElement;
    const button = (name: string) =>
      [...page.querySelectorAll('button')].find((item) => item.textContent!.includes(name))!;

    button('Bosse').click();
    page.querySelector('select')!.value = 'Hood';
    button('Ajouter dans cette zone').click();
    await fixture.whenStable();
    expect(marks()).toMatchObject([{ kind: 'Dent', zone: 'Hood', photoFileId: null }]);
    expect(page.textContent).toContain('Bosse, capot');

    button('Retirer').click();
    expect(marks()).toEqual([]);
  });
});
