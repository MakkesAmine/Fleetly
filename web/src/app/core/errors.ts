import { ApiError, toApiError } from './api';
import { I18n } from './i18n';

/** What went wrong and what to do about it, for each code of the API. */
const WORDS: Record<string, [fr: string, en: string]> = {
  OFFLINE: [
    'Le serveur ne répond pas. Vérifiez votre connexion, puis réessayez.',
    'The server does not answer. Check your connection, then try again.',
  ],
  UNEXPECTED: [
    'Une erreur est survenue de notre côté. Réessayez dans un instant.',
    'Something went wrong on our side. Try again in a moment.',
  ],
  BAD_REQUEST: [
    'Une information est absente ou mal écrite. Relisez le formulaire.',
    'Something is missing or badly written. Read the form again.',
  ],
  NOT_FOUND: ["Cette page n'existe pas ou plus.", 'This page does not exist, or not any more.'],
  SIGN_IN: ['Connectez-vous pour continuer.', 'Sign in to go on.'],
  ADMIN_ONLY: [
    "Seul un administrateur de l'agence peut faire cela.",
    'Only an administrator of the agency can do this.',
  ],
  TOO_MANY_REQUESTS: [
    'Trop de demandes en peu de temps. Attendez une minute.',
    'Too many requests in a short time. Wait a minute.',
  ],
  TRY_AGAIN: [
    "Quelqu'un vient de modifier la même chose. Réessayez.",
    'Someone has just changed the same thing. Try again.',
  ],
  ALREADY_EXISTS: ['Cela existe déjà.', 'This already exists.'],
  INVALID_VALUE: ['Une valeur dépasse ses limites.', 'A value is outside its limits.'],
  INVALID_PERIOD: [
    'Ces dates ne vont pas ensemble : la fin doit suivre le début. Une location dure {maximumDays} jours au plus.',
    'These dates do not fit together: the end must follow the beginning. A rental lasts {maximumDays} days at most.',
  ],
  // Accounts
  WRONG_CREDENTIALS: [
    'Adresse e-mail ou mot de passe incorrect.',
    'Wrong email address or password.',
  ],
  ACCOUNT_LOCKED: [
    'Trop de mots de passe faux. Réessayez dans 5 minutes.',
    'Too many wrong passwords. Try again in 5 minutes.',
  ],
  EMAIL_TAKEN: [
    'Un compte existe déjà avec cette adresse. Connectez-vous.',
    'An account already exists with this address. Sign in.',
  ],
  WEAK_PASSWORD: [
    'Choisissez un mot de passe d’au moins 10 caractères, moins courant.',
    'Choose a less common password of at least 10 characters.',
  ],
  OTHER_ADDRESS: [
    'Cette invitation est pour une autre adresse e-mail.',
    'This invitation is for another email address.',
  ],
  ALREADY_MEMBER: [
    "Cette personne fait déjà partie de l'équipe.",
    'This person is already in the team.',
  ],
  EMAIL_NOT_CONFIRMED: [
    'Confirmez d’abord votre adresse avec le code reçu par e-mail.',
    'First confirm your address with the code sent by email.',
  ],
  WRONG_CODE: [
    'Ce code est faux ou n’est plus valable. Vérifiez-le ou demandez-en un autre.',
    'This code is wrong or no longer valid. Check it or ask for another one.',
  ],
  CODE_JUST_SENT: [
    'Un code vient de partir. Attendez une minute avant d’en demander un autre.',
    'A code has just been sent. Wait a minute before asking for another one.',
  ],
  LINK_EXPIRED: [
    'Ce lien a déjà servi ou n’est plus valable. Demandez-en un autre.',
    'This link was already used or is no longer valid. Ask for another one.',
  ],
  SLUG_TAKEN: [
    'Cette adresse est déjà prise. Choisissez-en une autre.',
    'This address is already taken. Choose another one.',
  ],
  TOO_MANY_AGENCIES: [
    'Un compte ouvre trois agences au plus.',
    'One account opens three agencies at most.',
  ],
  LAST_ADMIN: [
    "L'agence doit garder au moins un administrateur.",
    'The agency must keep at least one administrator.',
  ],
  STILL_MEMBER: [
    "Demandez d'abord à votre administrateur de vous retirer de l'équipe.",
    'Ask your administrator to remove you from the team first.',
  ],
  LIVE_RESERVATIONS: [
    'Une réservation est encore en cours : terminez-la ou annulez-la.',
    'A reservation is still running: finish it or cancel it.',
  ],
  INVALID_BIRTH_DATE: [
    'La date de naissance ne va pas. Il faut avoir au moins 16 ans.',
    'This date of birth cannot be right. You must be 16 or older.',
  ],
  // Booking
  VEHICLE_TAKEN: [
    "Cette voiture vient d'être prise à ces dates. Choisissez-en une autre.",
    'This car has just been taken for these dates. Choose another one.',
  ],
  PRICE_CHANGED: [
    'Le prix a changé. Relisez-le avant de confirmer.',
    'The price has changed. Read it again before you confirm.',
  ],
  AGENCY_CLOSED: [
    "L'agence est fermée à cette heure. Elle ouvre de {opensAt} à {closesAt}.",
    'The agency is closed at that time. It opens from {opensAt} to {closesAt}.',
  ],
  DEPARTURE_OUT_OF_RANGE: [
    'Le départ doit être entre maintenant et un an.',
    'The departure must be between now and one year.',
  ],
  VEHICLE_TOO_OLD: [
    'Cette voiture quitte le parc de location avant la date de retour.',
    'This car leaves the rental fleet before the return.',
  ],
  VEHICLE_NOT_ACTIVE: ['Cette voiture ne se loue plus.', 'This car is no longer for rent.'],
  DRIVER_TOO_YOUNG: [
    'Le conducteur est trop jeune pour cette voiture.',
    'The driver is too young for this car.',
  ],
  LICENSE_TOO_RECENT: [
    'Le permis est trop récent pour cette voiture.',
    'The licence is too recent for this car.',
  ],
  TOO_MANY_UNPAID: [
    "Vous avez déjà {maximum} demandes en attente de paiement. Payez-les ou annulez-les avant d'en faire une autre.",
    'You already have {maximum} requests waiting for payment. Pay or cancel them before making another one.',
  ],
  // Payments
  NOTHING_TO_PAY: ["Il n'y a rien à régler.", 'There is nothing to settle.'],
  AMOUNT_TOO_HIGH: [
    'Ce montant dépasse ce qui reste. Le maximum est {maximumMillimes}.',
    'This is more than what is left. The maximum is {maximumMillimes}.',
  ],
  BALANCE_DUE: [
    'Il reste {amountMillimes} à payer avant de remettre les clés.',
    '{amountMillimes} is left to pay before the keys are handed over.',
  ],
  PAYMENT_CORRECTED: ['Cette ligne est déjà corrigée.', 'This line is already corrected.'],
  TRANSFER_UNAVAILABLE: [
    "Cette agence n'accepte pas encore les virements. Choisissez de payer à l'agence.",
    'This agency does not take bank transfers yet. Choose to pay at the agency.',
  ],
  INVALID_RIB: [
    'Ce RIB ne va pas : il a 20 chiffres, et les deux derniers doivent correspondre aux autres.',
    'This account number cannot be right: it has 20 digits, and the last two must match the others.',
  ],
  RESERVATION_STATUS: [
    "La réservation n'est plus dans l'état attendu. Rechargez la page.",
    'The reservation is no longer in the expected state. Reload the page.',
  ],
  RESERVATION_STARTED: [
    'Seule une réservation qui n’a pas commencé peut changer de voiture.',
    'Only a reservation that has not started can change car.',
  ],
  IDEMPOTENCY_REUSED: [
    'Cette demande a déjà servi. Rechargez la page.',
    'This request was already used. Reload the page.',
  ],
  // Handover
  NOT_THE_DAY: [
    'Trop tôt : les clés se remettent au plus tôt 2 heures avant le départ.',
    'Too early: the keys are handed over 2 hours before the departure at the earliest.',
  ],
  CAR_ALREADY_BLOCKED: [
    'La voiture est déjà immobilisée à ces dates.',
    'The car is already off the road for these dates.',
  ],
  CAR_ON_THE_ROAD: [
    'La voiture est encore chez un autre client.',
    'The car is still with another customer.',
  ],
  PAPERS_EXPIRED: [
    'Un papier de la voiture expire avant le retour. Mettez-le à jour ou changez de voiture.',
    'One of the papers of the car expires before the return. Update it or change car.',
  ],
  ODOMETER_BACKWARDS: [
    'Le compteur ne peut pas reculer. Il était à {lastKm} km.',
    'The odometer cannot go back. It was at {lastKm} km.',
  ],
  SIGNATURE_MISSING: [
    'Il manque la signature du client.',
    'The signature of the customer is missing.',
  ],
  SIGNATURE_UNREADABLE: [
    'La signature est illisible. Effacez-la et recommencez.',
    'The signature cannot be read. Erase it and start again.',
  ],
  DEPOSIT_MISSING: ["Bloquez d'abord la caution.", 'Hold the deposit first.'],
  DEPOSIT_EXCEEDED: [
    'On ne peut pas garder plus que la caution.',
    'You cannot keep more than the deposit.',
  ],
  DEPOSIT_REASON: ['Dites pourquoi vous gardez la caution.', 'Say why you keep the deposit.'],
  DEPOSIT_SETTLED: ['La caution est déjà réglée.', 'The deposit is already settled.'],
  IDENTITY_MISSING: [
    "Il manque la pièce d'identité de {driver}. Remplissez le contrat avant de remettre les clés.",
    'The identity document of {driver} is missing. Fill in the contract before you hand over the keys.',
  ],
  INVALID_NATIONAL_ID: [
    'Une carte d’identité tunisienne porte 8 chiffres.',
    'A Tunisian identity card has 8 digits.',
  ],
  CONTRACT_NOT_DRAFT: ['Le contrat est déjà signé.', 'The contract is already signed.'],
  CONTRACT_NOT_SIGNED: ["Le contrat n'est pas signé.", 'The contract is not signed.'],
  DOCUMENT_FROZEN: [
    'Un document signé ne peut plus changer.',
    'A signed document can no longer change.',
  ],
  TOO_MANY_DRIVERS: ['Quatre conducteurs au plus.', 'Four drivers at most.'],
  TOO_MANY_PHOTOS: ['Quarante photos au plus.', 'Forty photos at most.'],
  PHOTO_TOO_BIG: [
    'Cette photo est trop lourde. Elle pèse {maximumMegabytes} Mo au plus.',
    'This photo is too heavy. It weighs {maximumMegabytes} MB at most.',
  ],
  PHOTO_UNREADABLE: [
    'Seules les photos JPEG, PNG et WebP sont acceptées.',
    'Only JPEG, PNG and WebP photos are accepted.',
  ],
  IMPACT_CHANGED: [
    'Les réservations de cette voiture ont changé. Relisez la liste.',
    'The reservations of this car have changed. Read the list again.',
  ],
  UNSUITABLE_VEHICLE: [
    'Cette voiture ne convient pas à ce client : catégorie plus basse ou autre boîte.',
    'This car does not suit this customer: lower class or other gearbox.',
  ],
  // Fleet and money
  CLASS_IN_USE: [
    'Des voitures ou des réservations utilisent cette catégorie. Changez d’abord les voitures.',
    'Cars or reservations use this class. Change the cars first.',
  ],
  VEHICLE_TOO_OLD_TO_ENTER: [
    'La loi refuse cette voiture dans un parc de location. Elle doit avoir au plus {maximumMonths} mois.',
    'The law refuses this car in a rental fleet. It must be {maximumMonths} months old at most.',
  ],
  REGISTERED_IN_FUTURE: [
    'La première mise en circulation est dans le futur.',
    'The first registration is in the future.',
  ],
  VEHICLE_HAS_RESERVATIONS: [
    'Cette voiture a encore des réservations : déplacez-les ou annulez-les.',
    'This car still has reservations: move or cancel them.',
  ],
  TASK_NOT_FOR_THIS_CAR: [
    "Ce travail n'existe pas pour cette voiture.",
    'This work does not exist for this car.',
  ],
  DAMAGE_CASE_CLOSED: ['Ce dossier est déjà clos.', 'This case is already closed.'],
  INVOICE_INCOMPLETE: [
    "Il manque un nom, une adresse ou le matricule fiscal de l'agence.",
    'A name, an address or the tax number of the agency is missing.',
  ],
  ZONE_CROSSES: [
    'Les côtés de la zone se croisent. Placez les points dans l’ordre du tour.',
    'The sides of the zone cross. Place the points in the order of the outline.',
  ],
};

/** An amount travels in millimes and is read in dinars. */
const read = (name: string, value: unknown, i18n: Pick<I18n, 't'>) =>
  name.endsWith('Millimes')
    ? `${(Number(value) / 1000).toFixed(3).replace('.', i18n.t(',', '.'))} ${i18n.t('DT', 'TND')}`
    : String(value);

export function explain(error: unknown, i18n: Pick<I18n, 't'>): string {
  const { code, details } = toApiError(error);
  const words = i18n.t(...(WORDS[code] ?? WORDS['UNEXPECTED']));
  if (!words.includes('{')) return words;

  // A sentence that waits for a number the server did not give is left out.
  return words
    .split(/(?<=\.) /)
    .map((sentence) =>
      sentence.replace(/\{(\w+)\}/g, (gap, name: string) =>
        details[name] == null ? gap : read(name, details[name], i18n),
      ),
    )
    .filter((sentence) => !sentence.includes('{'))
    .join(' ');
}

export const isCode = (error: unknown, code: string): error is ApiError =>
  error instanceof ApiError && error.code === code;
