import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  Injector,
  linkedSignal,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, kept } from '../../core/api';
import type { CalendarDto, CalendarLine, CalendarVehicle } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { Live } from '../../core/live';
import { pageTitle } from '../../core/page-title';
import { addDays, Day, localHour } from '../../core/zoned';
import { BookingBar, BookingState } from '../../ui/booking-bar';
import { CarPhoto } from '../../ui/car-photo';
import { Drawer } from '../../ui/drawer';
import { Plate } from '../../ui/plate';
import { Say } from '../../ui/say';
import { Office } from '../office';
import { BlockPanel, BlockRequestData } from './block-panel';
import { LineData, LinePanel } from './line-panel';

const DAYS = 28;
const ROW = 60;

interface Bar {
  line: CalendarLine;
  state: BookingState;
  row: number;
  left: number;
  width: number;
  /** Share of the bar that is the rental itself; the rest is the preparation of the car. */
  rental: number;
  words: string;
}

interface Hold {
  bar: Bar;
  pointer: number;
  y: number;
  shift: number;
  moving: boolean;
}

/** Every car on a lane, every stay on its days. A reservation is moved to another car by dragging it. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [BookingBar, CarPhoto, MatButton, Plate, RouterLink],
  templateUrl: './calendar.html',
  styleUrl: './calendar.scss',
  host: { '[style.--days]': 'daysShown', '[style.--row.px]': 'rowHeight' },
})
export default class Calendar {
  private readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly say = inject(Say);
  private readonly drawer = inject(Drawer);
  private readonly injector = inject(Injector);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly office = inject(Office);
  protected readonly daysShown = DAYS;
  protected readonly rowHeight = ROW;

  protected readonly from = signal<Day>(addDays(this.format.today(), -3));
  private readonly resource = httpResource<CalendarDto>(() =>
    this.office.slug()
      ? { url: this.office.api('calendar'), params: { from: this.from(), days: DAYS } }
      : undefined,
  );
  private readonly received = kept(this.resource);
  /** A move is shown at once, then confirmed or taken back by the server. */
  private readonly moved = linkedSignal<CalendarDto | undefined, Map<string, string>>({
    source: this.received,
    computation: () => new Map(),
  });

  protected readonly className = signal<string | null>(null);
  protected readonly search = signal('');
  protected readonly classes = computed(() => [
    ...new Set(this.received()?.vehicles.map((vehicle) => vehicle.className)),
  ]);
  protected readonly vehicles = computed(() => {
    const words = this.search().trim().toLowerCase();
    return (this.received()?.vehicles ?? []).filter(
      (vehicle) =>
        (!this.className() || vehicle.className === this.className()) &&
        (!words ||
          `${vehicle.name} ${vehicle.plate}`.toLowerCase().includes(words) ||
          this.lines().some(
            (line) =>
              line.vehicleId === vehicle.id && line.customerName?.toLowerCase().includes(words),
          )),
    );
  });
  protected readonly lines = computed(() =>
    (this.received()?.lines ?? []).map((line) => ({
      ...line,
      vehicleId: this.moved().get(line.id) ?? line.vehicleId,
    })),
  );
  protected readonly days = computed(() =>
    Array.from({ length: DAYS }, (_, i) => addDays(this.from(), i)),
  );
  protected readonly today = computed(() => this.format.today());

  protected readonly bars = computed<Bar[]>(() => {
    const calendar = this.received();
    if (!calendar) return [];
    const [first, last] = [Date.parse(calendar.from), Date.parse(calendar.to)];
    const place = (at: number) =>
      ((Math.min(last, Math.max(first, at)) - first) / (last - first)) * 100;
    const rows = new Map(this.vehicles().map((vehicle, index) => [vehicle.id, index]));
    return this.lines().flatMap((line) => {
      const row = rows.get(line.vehicleId);
      if (row === undefined) return [];
      const end = line.rentalEndsAt ?? line.endsAt;
      const [left, right, rentalRight] = [
        place(Date.parse(line.startsAt)),
        place(Date.parse(line.endsAt)),
        place(Date.parse(end)),
      ];
      const width = right - left;
      return {
        line,
        row,
        left,
        width,
        state: stateOf(line),
        rental: width ? ((rentalRight - left) / width) * 100 : 100,
        words: `${line.customerName ?? line.title}, ${this.vehicles()[row].name}, ${this.format.moment(line.startsAt)} ${this.t('au', 'to')} ${this.format.moment(end)}`,
      };
    });
  });

  private readonly clock = signal(Date.now());
  protected readonly now = computed(() => {
    const calendar = this.received();
    if (!calendar) return undefined;
    const [first, last] = [Date.parse(calendar.from), Date.parse(calendar.to)];
    const at = this.clock();
    return at >= first && at < last
      ? {
          left: ((at - first) / (last - first)) * 100,
          hour: localHour(new Date(at), this.format.zone()),
        }
      : undefined;
  });

  protected readonly hold = signal<Hold | null>(null);
  /** The lane under the finger, and whether it can take the reservation. */
  protected readonly target = computed(() => {
    const hold = this.hold();
    if (!hold?.moving) return undefined;
    const row = Math.max(
      0,
      Math.min(this.vehicles().length - 1, Math.round(hold.bar.row + hold.shift / ROW)),
    );
    return { row, free: !this.clash(this.vehicles()[row], hold.bar.line) };
  });
  protected readonly shaken = signal<string | null>(null);
  protected readonly broken = signal<string | null>(null);
  private readonly board = viewChild<ElementRef<HTMLElement>>('board');

  constructor() {
    pageTitle(() => this.t('Calendrier', 'Calendar'));
    inject(Live)
      .calendar.pipe(takeUntilDestroyed())
      .subscribe(() => this.resource.reload());
    const timer = setInterval(() => this.clock.set(Date.now()), 30_000);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
    // Opens on yesterday, so that today is on the left with what is coming.
    let placed = false;
    effect(() => {
      const board = this.board()?.nativeElement;
      if (!board || placed || !untracked(this.now)) return;
      placed = true;
      const lanes = board.querySelector<HTMLElement>('.lanes')!;
      board.scrollLeft = (lanes.offsetWidth / DAYS) * 2;
    });
  }

  protected turn(days: number): void {
    this.from.update((from) => addDays(from, days));
  }

  protected goToday(): void {
    this.from.set(addDays(this.today(), -3));
  }

  protected dayAt(event: MouseEvent): Day {
    const box = (event.currentTarget as HTMLElement).getBoundingClientRect();
    return addDays(this.from(), Math.floor(((event.clientX - box.left) / box.width) * DAYS));
  }

  // ---------------------------------------------------------------- drag

  protected grab(event: PointerEvent, bar: Bar): void {
    if (event.button !== 0 || !movable(bar.line)) return;
    this.hold.set({ bar, pointer: event.pointerId, y: event.clientY, shift: 0, moving: false });
  }

  protected drag(event: PointerEvent): void {
    const hold = this.hold();
    if (!hold || hold.pointer !== event.pointerId) return;
    const shift = event.clientY - hold.y;
    if (!hold.moving) {
      if (Math.abs(shift) < 6) return;
      (event.currentTarget as HTMLElement).setPointerCapture(event.pointerId);
    }
    this.hold.set({ ...hold, shift, moving: true });
  }

  protected drop(): void {
    const [hold, target] = [this.hold(), this.target()];
    if (!hold || !target) return this.hold.set(null);
    const [line, vehicle] = [hold.bar.line, this.vehicles()[target.row]];
    // The click that follows the drop must not open the panel.
    setTimeout(() => this.hold.set(null));
    if (vehicle.id === line.vehicleId) return;
    const clash = this.clash(vehicle, line);
    if (clash) {
      this.shaken.set(line.id);
      setTimeout(() => this.shaken.set(null), 500);
      this.say.done(
        `${vehicle.name} ${this.t('est prise jusqu’au', 'is taken until')} ${this.format.moment(clash.endsAt)} (${clash.customerName ?? clash.title}).`,
      );
      return;
    }
    void this.move(line, vehicle);
  }

  protected cancel(): void {
    this.hold.set(null);
  }

  private clash(vehicle: CalendarVehicle, line: CalendarLine): CalendarLine | undefined {
    return this.lines().find(
      (other) =>
        other.vehicleId === vehicle.id &&
        other.id !== line.id &&
        other.startsAt < line.endsAt &&
        line.startsAt < other.endsAt,
    );
  }

  private async move(line: CalendarLine, vehicle: CalendarVehicle, undoing = false): Promise<void> {
    const before =
      this.vehicles().find((row) => row.id === line.vehicleId) ??
      this.received()!.vehicles.find((row) => row.id === line.vehicleId)!;
    this.moved.update((moved) => new Map(moved).set(line.id, vehicle.id));
    try {
      await this.api.put(this.office.api(`reservations/${line.reservationId}/vehicle`), {
        vehicleId: vehicle.id,
      });
      this.say.done(
        `${line.customerName} ${this.t('part en', 'leaves with')} ${vehicle.name}. ${this.t('Prix inchangé.', 'Same price.')}`,
        undoing
          ? undefined
          : {
              label: this.t('Annuler', 'Undo'),
              run: () => void this.move({ ...line, vehicleId: vehicle.id }, before, true),
            },
      );
    } catch (error) {
      this.moved.update((moved) => new Map(moved).set(line.id, before.id));
      this.say.failed(error);
    }
  }

  // ---------------------------------------------------------------- panels

  protected async openLine(bar: Bar): Promise<void> {
    if (this.hold()?.moving) return;
    const line = bar.line;
    const chosen = await this.drawer.pop<LineData, string>(
      LinePanel,
      {
        line,
        vehicle: this.vehicles()[bar.row],
        free: this.received()!.vehicles.filter(
          (vehicle) => vehicle.id !== line.vehicleId && !this.clash(vehicle, line),
        ),
      },
      this.injector,
    );
    if (chosen === 'changed') this.resource.reload();
    else if (chosen)
      await this.move(
        line,
        this.received()!.vehicles.find((vehicle) => vehicle.id === chosen)!,
      );
  }

  protected async block(vehicle: CalendarVehicle): Promise<void> {
    this.broken.set(vehicle.id);
    const message = await this.drawer.open<BlockRequestData, string>(
      BlockPanel,
      { vehicleId: vehicle.id, car: vehicle, kind: 'Damage' },
      this.injector,
    );
    this.broken.set(null);
    if (!message) return;
    this.resource.reload();
    this.say.done(message);
  }
}

const movable = (line: CalendarLine) =>
  line.status === 'Confirmed' || line.status === 'PendingPayment';

function stateOf(line: CalendarLine): BookingState {
  if (line.kind === 'Maintenance') return 'workshop';
  if (line.kind === 'Damage') return 'breakdown';
  if (line.status === 'InProgress') return 'out';
  return line.status === 'Completed' ? 'returned' : 'booked';
}
