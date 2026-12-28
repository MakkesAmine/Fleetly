import { inject, Injectable } from '@angular/core';
import type {
  AlertKind,
  BookingKind,
  CarEquipment,
  CarZone,
  CustomerMessageKind,
  DamageCaseStatus,
  DamageKind,
  DepositMethod,
  ExpenseCategory,
  FuelType,
  Gearbox,
  IdentityDocumentKind,
  InvoiceKind,
  LegalRuleCode,
  MaintenanceTask,
  MemberRole,
  MessageStatus,
  PaymentMethod,
  PaymentWay,
  ReservationStatus,
  VehicleBody,
  VehicleCategory,
  VehicleDocumentKind,
  VehicleState,
} from './api.types';
import { I18n } from './i18n';

type Words<K extends string> = Record<K, [fr: string, en: string]>;

const STATUS: Words<ReservationStatus> = {
  PendingPayment: ['Paiement attendu', 'Waiting for payment'],
  Confirmed: ['Confirmée', 'Confirmed'],
  InProgress: ['En cours', 'On the road'],
  Completed: ['Terminée', 'Completed'],
  Expired: ['Expirée', 'Expired'],
  Cancelled: ['Annulée', 'Cancelled'],
};
const CATEGORY: Words<VehicleCategory> = {
  City: ['Citadine', 'City car'],
  Electric: ['Électrique', 'Electric'],
  Sedan: ['Berline', 'Saloon'],
  Suv: ['SUV', 'SUV'],
  Van: ['Minibus', 'Minibus'],
};
const BODY: Words<VehicleBody> = {
  Hatch: ['Compacte', 'Hatchback'],
  Sedan: ['Berline', 'Saloon'],
  Suv: ['SUV', 'SUV'],
  Mono: ['Monospace', 'Minivan'],
  Van: ['Minibus', 'Minibus'],
};
const FUEL: Words<FuelType> = {
  Petrol: ['essence', 'petrol'],
  Diesel: ['diesel', 'diesel'],
  Hybrid: ['hybride', 'hybrid'],
  Electric: ['électrique', 'electric'],
};
const GEARBOX: Words<Gearbox> = {
  Manual: ['manuelle', 'manual'],
  Automatic: ['automatique', 'automatic'],
};
const STATE: Words<VehicleState> = {
  Free: ["À l'agence", 'At the agency'],
  OnTheRoad: ['Chez un client', 'With a customer'],
  Workshop: ["À l'atelier", 'In the workshop'],
  Gone: ['Sortie du parc', 'Left the fleet'],
};
const PAPER: Words<VehicleDocumentKind> = {
  OperatingCard: ["Carte d'exploitation", 'Operating card'],
  TechnicalInspection: ['Visite technique', 'Technical inspection'],
  Insurance: ['Assurance', 'Insurance'],
  RoadTax: ['Vignette', 'Road tax'],
};
const TASK: Words<MaintenanceTask> = {
  EngineOil: ['Vidange', 'Engine oil'],
  AirFilter: ['Filtre à air', 'Air filter'],
  SparkPlugs: ['Bougies', 'Spark plugs'],
  TimingBelt: ['Courroie de distribution', 'Timing belt'],
  GearboxOil: ['Huile de boîte', 'Gearbox oil'],
  BrakeFluid: ['Liquide de frein', 'Brake fluid'],
  BrakePads: ['Plaquettes de frein', 'Brake pads'],
  Tyres: ['Pneus', 'Tyres'],
  Coolant: ['Liquide de refroidissement', 'Coolant'],
  CabinFilter: ["Filtre d'habitacle", 'Cabin filter'],
  BatteryCheck: ['Contrôle de la batterie', 'Battery check'],
};
const DAMAGE: Words<DamageKind> = {
  Scratch: ['Rayure', 'Scratch'],
  Dent: ['Bosse', 'Dent'],
  Chip: ['Éclat', 'Chip'],
};
const ZONE: Words<CarZone> = {
  FrontLeft: ['Avant gauche', 'Front left'],
  FrontRight: ['Avant droit', 'Front right'],
  Hood: ['Capot', 'Bonnet'],
  DoorsLeft: ['Portes gauches', 'Left doors'],
  DoorsRight: ['Portes droites', 'Right doors'],
  Roof: ['Toit', 'Roof'],
  RearLeft: ['Arrière gauche', 'Rear left'],
  RearRight: ['Arrière droit', 'Rear right'],
  Trunk: ['Coffre', 'Boot'],
};
const CASE: Words<DamageCaseStatus> = {
  Open: ['Ouvert', 'Open'],
  InRepair: ['En réparation', 'In repair'],
  Closed: ['Clos', 'Closed'],
};
const EXPENSE: Words<ExpenseCategory> = {
  Maintenance: ['Entretien', 'Maintenance'],
  Repair: ['Réparations', 'Repairs'],
  Insurance: ['Assurance', 'Insurance'],
  Tax: ['Taxes', 'Taxes'],
  Fuel: ['Carburant', 'Fuel'],
  Cleaning: ['Nettoyage', 'Cleaning'],
  Rent: ['Loyer', 'Rent'],
  Salaries: ['Salaires', 'Salaries'],
  Financing: ['Crédit des voitures', 'Car financing'],
  Other: ['Autre', 'Other'],
};
const INVOICE: Words<InvoiceKind> = {
  Rental: ['Location', 'Rental'],
  Supplement: ['Supplément', 'Supplement'],
  CreditNote: ['Avoir', 'Credit note'],
};
const METHOD: Words<PaymentMethod> = {
  Cash: ['Espèces', 'Cash'],
  Card: ['Carte', 'Card'],
  Cheque: ['Chèque', 'Cheque'],
  BankTransfer: ['Virement', 'Bank transfer'],
};
const WAY: Words<PaymentWay> = {
  Transfer: ['par virement', 'by bank transfer'],
  OnSite: ["à l'agence", 'at the agency'],
};
const DELIVERY: Words<NonNullable<MessageStatus>> = {
  Waiting: ['en route', 'on its way'],
  Sent: ['envoyé', 'sent'],
  Failed: ['non remis', 'not delivered'],
  Skipped: ['pas envoyé', 'not sent'],
};
const ROLE: Words<MemberRole> = {
  Employee: ['Employé', 'Employee'],
  Admin: ['Administrateur', 'Administrator'],
};
const ALERT: Words<AlertKind> = {
  Geofence: ['Hors de la zone autorisée', 'Outside the authorized area'],
  Speed: ['Excès de vitesse', 'Speeding'],
  Idle: ['Arrêt prolongé pendant une location', 'Long stop during a rental'],
  DocumentExpiry: ['Papier à renouveler', 'Paper to renew'],
  EndOfOperation: ['Fin de location autorisée proche', 'End of the authorized rental life is near'],
  MaintenanceDue: ['Entretien à faire', 'Maintenance due'],
};
const MESSAGE: Words<CustomerMessageKind> = {
  Requested: [
    'Votre demande est enregistrée, la voiture est gardée.',
    'Your request is saved, the car is kept.',
  ],
  PaymentReminder: [
    'Il reste un paiement à faire pour garder la voiture.',
    'One payment is left to keep the car.',
  ],
  PaymentReceived: ["L'agence a reçu votre paiement.", 'The agency received your payment.'],
  PaidTooLate: [
    'Votre paiement est arrivé trop tard. L’agence vous le rend.',
    'Your payment arrived too late. The agency gives it back.',
  ],
  Refunded: ["L'agence vous a rendu de l'argent.", 'The agency gave you money back.'],
  Confirmed: ['Votre réservation est confirmée.', 'Your reservation is confirmed.'],
  Expired: ["Votre demande n'a pas été payée à temps.", 'Your request was not paid in time.'],
  VehicleChanged: [
    "L'agence a changé votre voiture. Le prix ne change pas.",
    'The agency changed your car. The price does not change.',
  ],
  CancelledByAgency: [
    "L'agence a annulé la réservation. Elle vous rend tout ce que vous avez payé.",
    'The agency cancelled the reservation. It gives back all you paid.',
  ],
  CancelledByCustomer: ['Vous avez annulé la réservation.', 'You cancelled the reservation.'],
  PickupReminder: ['Votre départ approche.', 'Your pick-up is close.'],
  ReturnReminder: ['Le retour de la voiture approche.', 'The return of the car is close.'],
  Late: ['La voiture devait déjà être revenue.', 'The car should already be back.'],
  Extended: ['Votre location est prolongée.', 'Your rental is extended.'],
  Closed: [
    'La voiture est rendue, le contrat est clos.',
    'The car is back, the contract is closed.',
  ],
  ContractSent: [
    'Votre contrat est prêt : lisez-le avant de venir chercher la voiture.',
    'Your contract is ready: read it before you come for the car.',
  ],
};
/** The same messages, named for the team. */
const NOTICE: Words<CustomerMessageKind> = {
  Requested: ['Demande reçue', 'Request received'],
  PaymentReminder: ['Rappel de paiement', 'Payment reminder'],
  PaymentReceived: ['Paiement reçu', 'Payment received'],
  PaidTooLate: ['Paiement arrivé trop tard', 'Payment too late'],
  Refunded: ['Remboursement', 'Refund'],
  Confirmed: ['Réservation confirmée', 'Reservation confirmed'],
  Expired: ['Délai de paiement passé', 'Time to pay over'],
  VehicleChanged: ['Voiture changée', 'Car changed'],
  CancelledByAgency: ['Annulée par l’agence', 'Cancelled by the agency'],
  CancelledByCustomer: ['Annulée par le client', 'Cancelled by the customer'],
  ContractSent: ['Contrat à lire', 'Contract to read'],
  PickupReminder: ['Rappel du départ', 'Pick-up reminder'],
  ReturnReminder: ['Rappel du retour', 'Return reminder'],
  Late: ['Retour en retard', 'Late return'],
  Extended: ['Location prolongée', 'Rental extended'],
  Closed: ['Merci, location terminée', 'Thank you, rental over'],
};
const IDENTITY: Words<IdentityDocumentKind> = {
  NationalId: ["Carte d'identité (CIN)", 'National identity card'],
  Passport: ['Passeport', 'Passport'],
  ResidencePermit: ['Carte de séjour', 'Residence permit'],
};
const DEPOSIT: Words<DepositMethod> = {
  Card: ['Carte bancaire', 'Bank card'],
  Cash: ['Espèces', 'Cash'],
  Cheque: ['Chèque', 'Cheque'],
};
const EQUIPMENT: Words<CarEquipment> = {
  RegistrationCard: ['Carte grise', 'Registration card'],
  InsuranceCertificate: ["Attestation d'assurance", 'Insurance certificate'],
  AccidentReport: ['Constat amiable', 'Accident report form'],
  SpareWheel: ['Roue de secours', 'Spare wheel'],
  Jack: ['Cric et clé', 'Jack and wrench'],
  WarningTriangle: ['Triangle', 'Warning triangle'],
  SafetyVest: ['Gilet', 'Safety vest'],
  FireExtinguisher: ['Extincteur', 'Fire extinguisher'],
  FloorMats: ['Tapis de sol', 'Floor mats'],
  ChargingCable: ['Câble de recharge', 'Charging cable'],
  ChildSeat: ['Siège enfant', 'Child seat'],
};
const BLOCK: Words<BookingKind> = {
  Rental: ['Location', 'Rental'],
  Maintenance: ['Atelier', 'Workshop'],
  Damage: ['Panne ou dégât', 'Breakdown or damage'],
};
const LAW: Words<LegalRuleCode> = {
  VatRate: ['TVA de la location', 'VAT on rentals'],
  StampDuty: ['Droit de timbre par facture', 'Stamp duty per invoice'],
  DailyLevy: ["Prélèvement de l'État par jour loué", 'State levy per rental day'],
  MaxAgeUpTo5Hp: ["Âge maximum, jusqu'à 5 CV", 'Maximum age, up to 5 fiscal HP'],
  MaxAge6Hp: ['Âge maximum, 6 CV', 'Maximum age, 6 fiscal HP'],
  MaxAgeFrom7Hp: ['Âge maximum, 7 CV et plus', 'Maximum age, 7 fiscal HP and more'],
  EntryAgeUnder7Hp: [
    "Âge maximum à l'entrée, moins de 7 CV",
    'Maximum age on entry, under 7 fiscal HP',
  ],
  EntryAgeFrom7Hp: [
    "Âge maximum à l'entrée, 7 CV et plus",
    'Maximum age on entry, 7 fiscal HP and more',
  ],
  MinimumFleet: ["Parc minimum d'une agence", 'Minimum fleet of an agency'],
  FirstInspection: ['Première visite technique', 'First technical inspection'],
  InspectionInterval: ['Intervalle entre deux visites', 'Interval between two inspections'],
};

/** The words of the business, the same everywhere in the application. */
@Injectable({ providedIn: 'root' })
export class Labels {
  private readonly i18n = inject(I18n);

  readonly status = this.reader(STATUS);
  readonly category = this.reader(CATEGORY);
  readonly body = this.reader(BODY);
  readonly fuel = this.reader(FUEL);
  readonly gearbox = this.reader(GEARBOX);
  readonly state = this.reader(STATE);
  readonly paper = this.reader(PAPER);
  readonly task = this.reader(TASK);
  readonly damage = this.reader(DAMAGE);
  readonly zone = this.reader(ZONE);
  readonly damageCase = this.reader(CASE);
  readonly expense = this.reader(EXPENSE);
  readonly invoice = this.reader(INVOICE);
  readonly method = this.reader(METHOD);
  readonly way = this.reader(WAY);
  readonly delivery = this.reader(DELIVERY);
  readonly role = this.reader(ROLE);
  readonly alert = this.reader(ALERT);
  readonly message = this.reader(MESSAGE);
  readonly notice = this.reader(NOTICE);
  readonly block = this.reader(BLOCK);
  readonly law = this.reader(LAW);
  readonly identity = this.reader(IDENTITY);
  readonly depositMethod = this.reader(DEPOSIT);
  readonly equipment = this.reader(EQUIPMENT);

  private reader<K extends string>(words: Words<K>) {
    return (key: K) => {
      const [fr, en] = words[key];
      return this.i18n.t(fr, en);
    };
  }
}

export const keysOf = {
  papers: Object.keys(PAPER) as VehicleDocumentKind[],
  tasks: Object.keys(TASK) as MaintenanceTask[],
  damages: Object.keys(DAMAGE) as DamageKind[],
  zones: Object.keys(ZONE) as CarZone[],
  expenses: Object.keys(EXPENSE) as ExpenseCategory[],
  bodies: Object.keys(BODY) as VehicleBody[],
  fuels: Object.keys(FUEL) as FuelType[],
  gearboxes: Object.keys(GEARBOX) as Gearbox[],
  statuses: Object.keys(STATUS) as ReservationStatus[],
  identities: Object.keys(IDENTITY) as IdentityDocumentKind[],
  depositMethods: Object.keys(DEPOSIT) as DepositMethod[],
  methods: Object.keys(METHOD) as PaymentMethod[],
  categories: Object.keys(CATEGORY) as VehicleCategory[],
  equipment: Object.keys(EQUIPMENT) as CarEquipment[],
};
