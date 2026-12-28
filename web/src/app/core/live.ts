import type { HubConnection } from '@microsoft/signalr';
import { DestroyRef, inject, Injectable, signal } from '@angular/core';
import { Subject } from 'rxjs';

export interface LivePosition {
  vehicleId: string;
  longitude: number;
  latitude: number;
  speedKmh: number;
  heading: number;
  at: string;
}

/** The open line with the server while someone works in the office: positions, calendar, alerts. */
@Injectable()
export class Live {
  private connection?: HubConnection;
  private closed = false;

  readonly connected = signal(false);
  readonly positions = new Subject<LivePosition[]>();
  readonly calendar = new Subject<void>();
  readonly alerts = new Subject<void>();

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.closed = true;
      void this.connection?.stop();
    });
  }

  async watch(agency: string): Promise<void> {
    const { HubConnectionBuilder, LogLevel } = await import('@microsoft/signalr');
    const connection = new HubConnectionBuilder()
      .withUrl('/api/live')
      .withAutomaticReconnect({ nextRetryDelayInMilliseconds: () => 3000 })
      .configureLogging(LogLevel.None)
      .build();
    this.connection = connection;
    connection.on('Positions', (batch: LivePosition[]) => this.positions.next(batch));
    connection.on('CalendarChanged', () => this.calendar.next());
    connection.on('AlertsChanged', () => this.alerts.next());
    connection.onreconnecting(() => this.connected.set(false));
    connection.onreconnected(async () => {
      await connection.invoke('Watch', agency);
      this.connected.set(true);
      // Something may have changed while the line was cut.
      this.calendar.next();
      this.alerts.next();
    });
    while (!this.closed) {
      try {
        await connection.start();
        await connection.invoke('Watch', agency);
        this.connected.set(true);
        return;
      } catch {
        await connection.stop();
        await new Promise((resolve) => setTimeout(resolve, 3000));
      }
    }
  }
}
