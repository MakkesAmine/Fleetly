import { TestBed } from '@angular/core/testing';
import { I18n } from '../core/i18n';
import { Plate } from './plate';

describe('Plate', () => {
  it('shows a Tunisian plate and reads it in order', async () => {
    const fixture = TestBed.createComponent(Plate);
    fixture.componentRef.setInput('plate', '000 TU 0118');
    await fixture.whenStable();

    const plate = fixture.nativeElement as HTMLElement;
    const parts = [...plate.querySelectorAll('bdi')].map((part) => part.textContent);
    expect(parts).toEqual(['000', 'تونس', '0118']);
    const said = () => plate.querySelector('[role=img]')?.getAttribute('aria-label');
    TestBed.inject(I18n).lang.set('fr');
    await fixture.whenStable();
    expect(said()).toBe('Plaque 000 Tunisie 0118');
    TestBed.inject(I18n).lang.set('en');
    await fixture.whenStable();
    expect(said()).toBe('Plate 000 Tunisia 0118');
  });
});
