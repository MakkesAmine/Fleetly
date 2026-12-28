import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { I18n } from '../../core/i18n';

type Words = [fr: string, en: string];
/** Also given to search engines, word for word. */
export const QUESTIONS: [question: Words, answer: Words][] = [
  [
    ['Que comprend le prix affiché ?', 'What does the price include?'],
    [
      'La location, la TVA, le prélèvement de l’État par jour loué et le timbre fiscal. Seule la caution s’y ajoute : vous la donnez au départ, elle est rendue au retour.',
      'The rental, VAT, the State levy per rental day and the stamp duty. Only the deposit is added: you give it at pick-up, and it is given back at the return.',
    ],
  ],
  [
    ['Comment payer ?', 'How do I pay?'],
    [
      'La moitié ou la totalité pour confirmer, par virement ou directement à l’agence. Le reste se paie au départ. La voiture vous est gardée pendant ce temps, et le site ne demande jamais de carte bancaire.',
      'Half or all of it to confirm, by bank transfer or directly at the agency. The rest is paid at pick-up. The car is kept for you in the meantime, and the site never asks for a bank card.',
    ],
  ],
  [
    ['Combien de temps puis-je garder la voiture ?', 'How long can I keep the car?'],
    [
      'De une heure à 90 jours. Pendant la location, vous pouvez prolonger si personne n’attend la voiture : l’agence prépare un avenant que vous signez.',
      'From one hour to 90 days. During the rental you can extend if nobody is waiting for the car: the agency prepares an amendment that you sign.',
    ],
  ],
  [
    ['De quels papiers ai-je besoin ?', 'Which papers do I need?'],
    [
      'Votre permis de conduire et une pièce d’identité : carte d’identité, passeport ou carte de séjour. L’âge et l’ancienneté du permis demandés sont écrits sur chaque voiture.',
      'Your driving licence and an identity document: identity card, passport or residence permit. The age and years of licence required are written on each car.',
    ],
  ],
  [
    ['Et si la voiture réservée tombe en panne ?', 'What if the car I booked breaks down?'],
    [
      'L’agence vous donne une autre voiture libre, de la même catégorie ou au-dessus, au même prix. S’il n’y en a pas, elle vous rend tout ce que vous avez payé.',
      'The agency gives you another free car, of the same class or higher, at the same price. If there is none, it gives back all you paid.',
    ],
  ],
  [
    ['Puis-je annuler ?', 'Can I cancel?'],
    [
      'Oui, depuis votre espace. L’annulation est gratuite jusqu’au délai écrit dans les conditions de l’agence ; ensuite, une partie du prix est gardée.',
      'Yes, from your space. Cancelling is free up to the time written in the terms of the agency; after that, part of the price is kept.',
    ],
  ],
];

@Component({
  selector: 'fl-questions',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2>{{ t('Avant de réserver', 'Before you book') }}</h2>
    <div>
      @for (row of questions; track $index) {
        <details name="questions" [open]="$first">
          <summary>{{ t(...row[0]) }}</summary>
          <p>{{ t(...row[1]) }}</p>
        </details>
      }
    </div>
  `,
  styles: `
    :host {
      display: grid;
      grid-template-columns: minmax(0, 0.7fr) minmax(0, 1.3fr);
      gap: 24px clamp(30px, 6vw, 110px);
      padding: clamp(40px, 5vw, 80px) var(--side) clamp(64px, 8vw, 120px);
      interpolate-size: allow-keywords;
    }
    h2 {
      font-size: clamp(29px, 3.4vw, 50px);
    }
    details {
      border-bottom: 3px dashed var(--fl-line);
    }
    details::details-content {
      height: 0;
      overflow: clip;
      transition:
        height 0.35s var(--fl-soft),
        content-visibility 0.35s allow-discrete;
    }
    details[open]::details-content {
      height: auto;
    }
    summary {
      padding: 17px 0;
      font: 700 clamp(19px, 1.7vw, 23px) / 1.3 var(--fl-display);
      cursor: pointer;
    }
    summary::marker {
      color: #1784c4;
    }
    p {
      max-width: 68ch;
      padding: 0 0 20px 22px;
      font-size: 17px;
    }
    @media (max-width: 820px) {
      :host {
        grid-template-columns: minmax(0, 1fr);
      }
    }
  `,
})
export class Questions {
  protected readonly t = inject(I18n).t;
  protected readonly questions = QUESTIONS;
}
