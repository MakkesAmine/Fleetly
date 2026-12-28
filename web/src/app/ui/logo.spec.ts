import { TestBed } from '@angular/core/testing';
import { Logo } from './logo';

describe('Logo', () => {
  it('is an image with a name when it stands alone', async () => {
    const fixture = TestBed.createComponent(Logo);
    fixture.componentRef.setInput('label', 'Fleetly');
    await fixture.whenStable();

    const svg = (fixture.nativeElement as HTMLElement).querySelector('svg')!;
    expect(svg.getAttribute('role')).toBe('img');
    expect(svg.getAttribute('aria-label')).toBe('Fleetly');
    expect(svg.hasAttribute('aria-hidden')).toBe(false);
  });

  it('is hidden from screen readers next to the written name', async () => {
    const fixture = TestBed.createComponent(Logo);
    await fixture.whenStable();

    const svg = (fixture.nativeElement as HTMLElement).querySelector('svg')!;
    expect(svg.getAttribute('aria-hidden')).toBe('true');
    expect(svg.hasAttribute('role')).toBe(false);
  });
});
