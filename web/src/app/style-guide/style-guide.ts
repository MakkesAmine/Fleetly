import { ChangeDetectionStrategy, Component, computed, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { BookingBar } from '../ui/booking-bar';
import { Logo } from '../ui/logo';
import { Plate } from '../ui/plate';
import { stretchForDays } from '../ui/stretch';

/** Every building block of the interface on one page, to compare with the validated design. */
@Component({
  selector: 'fl-style-guide',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    BookingBar,
    Logo,
    MatButtonModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    Plate,
  ],
  templateUrl: './style-guide.html',
  styleUrl: './style-guide.scss',
})
export class StyleGuide {
  /** A new number builds the logo again, which plays its opening. */
  protected readonly openings = signal(1);

  protected readonly days = signal(3);
  protected readonly daysText = computed(() => `${this.days()} jour${this.days() > 1 ? 's' : ''}`);
  protected readonly daysStretch = computed(() => stretchForDays(this.days()));

  protected readonly colours = [
    { name: 'Chaux', hex: '#F2F8F9', share: 5, ground: 'limewash' },
    { name: 'Bleu pétrole', hex: '#0B3B46', share: 3.4, ground: 'petrol' },
    { name: 'Azur', hex: '#35B4F2', share: 2.2, ground: 'azure' },
    { name: 'Pêche', hex: '#FFB996', share: 1.5, ground: 'peach' },
    { name: 'Asphalte', hex: '#3C4C53', share: 1.4, ground: 'asphalt' },
    { name: 'Feu stop', hex: '#C92A23', share: 1, ground: 'stop' },
  ];

  protected readonly states = [
    { state: 'booked', text: 'Amira B.', name: 'Réservée' },
    { state: 'out', text: 'Sami K.', name: 'Chez le client' },
    { state: 'returned', text: 'Nour H.', name: 'Rendue' },
    { state: 'workshop', text: 'Pneus', name: "À l'atelier" },
    { state: 'breakdown', text: 'Panne', name: 'En panne' },
  ] as const;

  protected replay(): void {
    this.openings.update((count) => count + 1);
  }

  protected setDays(event: Event): void {
    this.days.set((event.target as HTMLInputElement).valueAsNumber);
  }
}
