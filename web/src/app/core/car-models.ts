import type { VehicleBody } from './api.types';

/** The models whose photo is kept on this site. Choosing one fills in the record of a new car. */
export interface CarModel {
  key: string;
  name: string;
  body: VehicleBody;
  fiscalPower: number;
  paint: string;
  seats: number;
}

const model = (
  key: string,
  name: string,
  body: VehicleBody,
  fiscalPower: number,
  paint: string,
  seats = 5,
): CarModel => ({ key, name, body, fiscalPower, paint, seats });

export const CAR_MODELS: CarModel[] = [
  model('byd-dolphin', 'BYD Dolphin', 'Mono', 5, '#0f7f96'),
  model('dacia-duster', 'Dacia Duster', 'Suv', 6, '#6e7f8a'),
  model('dacia-sandero', 'Dacia Sandero Stepway', 'Hatch', 5, '#c8641f'),
  model('ford-kuga', 'Ford Kuga', 'Suv', 9, '#3f5c7e'),
  model('ford-puma', 'Ford Puma', 'Suv', 6, '#1c5fc0'),
  model('ford-tourneo', 'Ford Tourneo Custom', 'Van', 9, '#b8373a', 9),
  model('hyundai-creta', 'Hyundai Creta', 'Suv', 6, '#be2a2a'),
  model('hyundai-i10', 'Hyundai Grand i10', 'Hatch', 5, '#b3202c'),
  model('hyundai-staria', 'Hyundai Staria', 'Van', 8, '#1a1d2b', 9),
  model('hyundai-tucson', 'Hyundai Tucson', 'Suv', 10, '#ebebe7'),
  model('hyundai-i20', 'Hyundai i20', 'Hatch', 5, '#eef0f2'),
  model('kia-picanto', 'Kia Picanto', 'Hatch', 5, '#6b7072'),
  model('mg-4', 'MG 4', 'Mono', 5, '#3da3dd'),
  model('mg-5', 'MG 5', 'Sedan', 6, '#64676d'),
  model('mg-zs', 'MG ZS', 'Suv', 6, '#e9eaec'),
  model('peugeot-208', 'Peugeot 208', 'Hatch', 5, '#1f6fc4'),
  model('renault-clio', 'Renault Clio', 'Hatch', 6, '#b9b4a8'),
  model('suzuki-swift', 'Suzuki Swift', 'Hatch', 4, '#d9dad6'),
  model('toyota-corolla', 'Toyota Corolla', 'Sedan', 7, '#b7c2cc'),
  model('toyota-hiace', 'Toyota HiAce', 'Van', 10, '#b4bcc2', 9),
  model('toyota-yaris', 'Toyota Yaris', 'Hatch', 6, '#d5d6d8'),
  model('volkswagen-caravelle', 'Volkswagen Caravelle', 'Van', 9, '#e6e7e4', 9),
  model('volkswagen-golf', 'Volkswagen Golf 8', 'Hatch', 6, '#a9afb2'),
  model('volkswagen-polo', 'Volkswagen Polo', 'Hatch', 5, '#e4e6e9'),
  model('volkswagen-t-roc', 'Volkswagen T-Roc', 'Suv', 7, '#1d3e9c'),
  model('volkswagen-virtus', 'Volkswagen Virtus', 'Sedan', 6, '#edeff1'),
];

const NAMES = new Map(CAR_MODELS.map((car) => [car.key, car.name]));
export const nameOf = (key: string): string => NAMES.get(key) ?? '';
