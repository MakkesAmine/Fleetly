import { ApiError } from './api';
import { explain } from './errors';

describe('explain', () => {
  const french = { t: (fr: string) => fr };

  it('gives the exact limit when the server sends it', () => {
    const refusal = new ApiError(422, 'VEHICLE_TOO_OLD_TO_ENTER', { maximumMonths: 3 });
    expect(explain(refusal, french)).toBe(
      'La loi refuse cette voiture dans un parc de location. Elle doit avoir au plus 3 mois.',
    );
  });

  it('leaves out a sentence whose number is unknown', () => {
    expect(explain(new ApiError(422, 'ODOMETER_BACKWARDS'), french)).toBe(
      'Le compteur ne peut pas reculer.',
    );
  });

  it('never shows a code nobody has translated', () => {
    expect(explain(new ApiError(500, 'SOMETHING_NEW'), french)).toMatch(/^Une erreur est survenue/);
  });
});
