import { httpResource } from '@angular/common/http';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  linkedSignal,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButton } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import type { GeoJSONSource, Map as MapView, Marker } from 'maplibre-gl';
import { Api, kept } from '../../core/api';
import type { GeofenceDto, MapDto, MapVehicle, TrackPoint } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Live } from '../../core/live';
import { pageTitle } from '../../core/page-title';
import { Ask } from '../../ui/ask';
import { Car } from '../../ui/car';
import { Say } from '../../ui/say';
import { Office } from '../office';

type Corner = [number, number];
const NO_SHAPES = { type: 'FeatureCollection' as const, features: [] };
// Two positions are 2 s apart: the car slides from one to the next instead of jumping.
const GLIDE = 2000;

/** Where the rented cars are now, on a real map (OpenStreetMap). A demo agency has simulated positions. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Car, MatButton, RouterLink],
  templateUrl: './live-map.html',
  styleUrls: ['./live-map.scss'],
})
export default class LiveMap {
  protected readonly i18n = inject(I18n);
  private readonly api = inject(Api);
  private readonly say = inject(Say);
  private readonly ask = inject(Ask);
  protected readonly t = this.i18n.t;
  protected readonly format = inject(Format);
  protected readonly office = inject(Office);

  private readonly resource = httpResource<MapDto>(() =>
    this.office.slug() ? this.office.api('map') : undefined,
  );
  protected readonly data = kept(this.resource);
  private readonly positions = linkedSignal<MapDto | undefined, Map<string, MapVehicle>>({
    source: this.data,
    computation: (data) => new Map(data?.vehicles.map((vehicle) => [vehicle.id, vehicle])),
  });
  protected readonly vehicles = computed(() =>
    [...this.positions().values()].sort(
      (a, b) =>
        Number(!!b.reservationId) - Number(!!a.reservationId) || a.name.localeCompare(b.name),
    ),
  );
  protected readonly rolling = computed(
    () => this.vehicles().filter((vehicle) => vehicle.speedKmh > 0).length,
  );
  protected readonly chosen = signal<string | null>(null);
  protected readonly followed = computed(() => this.positions().get(this.chosen() ?? ''));
  protected readonly hours = signal(3);
  private readonly track = httpResource<TrackPoint[]>(() =>
    this.chosen()
      ? { url: this.office.api(`vehicles/${this.chosen()}/track`), params: { hours: this.hours() } }
      : undefined,
  );

  /** The corners of the zone being drawn, or null. */
  protected readonly drawing = signal<Corner[] | null>(null);
  protected readonly zoneName = signal('');
  protected readonly broken = signal(false);

  private readonly box = viewChild.required<ElementRef<HTMLElement>>('box');
  private readonly view = signal<MapView | undefined>(undefined);
  private readonly markers = new Map<string, { marker: Marker; frame: number }>();
  private readonly destroyed = inject(DestroyRef);

  constructor() {
    pageTitle(() => this.t('Carte', 'Map'));
    const live = inject(Live);
    live.positions.pipe(takeUntilDestroyed()).subscribe((batch) => {
      const known = this.positions();
      if (batch.some((position) => !known.has(position.vehicleId)))
        return void this.resource.reload();
      this.positions.update((map) => {
        const next = new Map(map);
        for (const { vehicleId, ...position } of batch) {
          const before = next.get(vehicleId)!;
          next.set(vehicleId, {
            ...before,
            ...position,
            stoppedSince: position.speedKmh > 0 ? null : (before.stoppedSince ?? position.at),
          });
        }
        return next;
      });
    });
    live.calendar.pipe(takeUntilDestroyed()).subscribe(() => this.resource.reload());
    afterNextRender(() => void this.open());

    effect(() => {
      const view = this.view();
      if (view) this.showCars(view, this.vehicles(), this.chosen());
    });
    effect(() =>
      this.shapes(
        'zones',
        (this.data()?.zones ?? []).map((zone) => JSON.parse(zone.area)),
      ),
    );
    effect(() => {
      const points = this.track.hasValue() && this.chosen() ? this.track.value() : [];
      this.shapes(
        'track',
        points.length > 1
          ? [
              {
                type: 'LineString',
                coordinates: points.map((point) => [point.longitude, point.latitude]),
              },
            ]
          : [],
      );
    });
    effect(() => {
      const corners = this.drawing() ?? [];
      const line = corners.length > 2 ? [...corners, corners[0]] : corners;
      this.shapes('drawing', [
        ...(line.length > 1 ? [{ type: 'LineString', coordinates: line }] : []),
        ...corners.map((corner) => ({ type: 'Point', coordinates: corner })),
      ]);
    });
  }

  /** The library of the map is heavy: it is loaded only on this page. */
  private async open(): Promise<void> {
    const [{ Map: MapView, NavigationControl, AttributionControl, setWorkerUrl }] =
      await Promise.all([import('maplibre-gl'), addStyle()]);
    if (this.destroyed.destroyed) return;
    setWorkerUrl(new URL('maplibre/maplibre-gl-worker.mjs', document.baseURI).href);
    const view = new MapView({
      container: this.box().nativeElement,
      style: 'https://tiles.openfreemap.org/styles/liberty',
      center: [10.18, 36.8],
      zoom: 7.4,
      attributionControl: false,
      dragRotate: false,
      pitchWithRotate: false,
    });
    this.destroyed.onDestroy(() => {
      this.markers.forEach(({ frame }) => cancelAnimationFrame(frame));
      view.remove();
    });
    view.touchZoomRotate.disableRotation();
    view.addControl(new AttributionControl({ compact: true }));
    view.addControl(new NavigationControl({ showCompass: false }), 'top-right');
    view.on('click', (event) => {
      if (this.drawing())
        this.drawing.update((corners) => [...corners!, [event.lngLat.lng, event.lngLat.lat]]);
      else this.chosen.set(null);
    });
    // Without the network there is no background, but the cars and the list still work.
    view.once('error', () => this.broken.set(!view.isStyleLoaded()));
    view.once('load', () => {
      this.broken.set(false);
      for (const name of ['zones', 'track', 'drawing'])
        view.addSource(name, { type: 'geojson', data: NO_SHAPES });
      view.addLayer({
        id: 'zones',
        type: 'fill',
        source: 'zones',
        paint: { 'fill-color': '#35b4f2', 'fill-opacity': 0.1 },
      });
      view.addLayer({
        id: 'zones-edge',
        type: 'line',
        source: 'zones',
        paint: { 'line-color': '#0b3b46', 'line-width': 2.5, 'line-dasharray': [3, 2] },
      });
      view.addLayer({
        id: 'track',
        type: 'line',
        source: 'track',
        layout: { 'line-cap': 'round', 'line-join': 'round' },
        paint: { 'line-color': '#0b3b46', 'line-width': 5 },
      });
      view.addLayer({
        id: 'drawing',
        type: 'line',
        source: 'drawing',
        paint: { 'line-color': '#c92a23', 'line-width': 3 },
      });
      view.addLayer({
        id: 'corners',
        type: 'circle',
        source: 'drawing',
        filter: ['==', '$type', 'Point'],
        paint: { 'circle-color': '#c92a23', 'circle-radius': 6 },
      });
      this.view.set(view);
      this.showAll();
    });
  }

  private shapes(source: string, geometries: unknown[]): void {
    const view = this.view();
    const features = geometries.map((geometry) => ({ type: 'Feature', properties: {}, geometry }));
    (view?.getSource(source) as GeoJSONSource | undefined)?.setData({
      type: 'FeatureCollection',
      features,
    } as Parameters<GeoJSONSource['setData']>[0]);
  }

  private async showCars(
    view: MapView,
    vehicles: MapVehicle[],
    chosen: string | null,
  ): Promise<void> {
    const { Marker } = await import('maplibre-gl');
    for (const vehicle of vehicles) {
      let item = this.markers.get(vehicle.id);
      if (!item) {
        const element = document.createElement('button');
        element.type = 'button';
        element.className = 'fl-pin';
        element.innerHTML =
          '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 2l7 18-7-4-7 4z"/></svg>';
        element.addEventListener('click', (event) => {
          event.stopPropagation();
          this.chosen.set(vehicle.id);
        });
        item = {
          marker: new Marker({ element })
            .setLngLat([vehicle.longitude, vehicle.latitude])
            .addTo(view),
          frame: 0,
        };
        this.markers.set(vehicle.id, item);
      }
      const element = item.marker.getElement();
      element.setAttribute('aria-label', `${vehicle.name}, ${vehicle.speedKmh} km/h`);
      element.classList.toggle('chosen', vehicle.id === chosen);
      element.classList.toggle('stopped', vehicle.speedKmh === 0);
      element.classList.toggle('fast', this.tooFast(vehicle));
      element.style.setProperty('--paint', vehicle.paint);
      element.querySelector('svg')!.style.rotate = `${vehicle.heading}deg`;
      this.glide(item, [vehicle.longitude, vehicle.latitude]);
    }
    for (const [id, item] of this.markers) {
      if (vehicles.some((vehicle) => vehicle.id === id)) continue;
      cancelAnimationFrame(item.frame);
      item.marker.remove();
      this.markers.delete(id);
    }
  }

  private glide(item: { marker: Marker; frame: number }, to: Corner): void {
    cancelAnimationFrame(item.frame);
    const from = item.marker.getLngLat();
    if (
      matchMedia('(prefers-reduced-motion: reduce)').matches ||
      Math.hypot(to[0] - from.lng, to[1] - from.lat) > 0.05
    ) {
      item.marker.setLngLat(to);
      return;
    }
    const start = performance.now();
    const step = (now: number) => {
      const done = Math.min(1, (now - start) / GLIDE);
      item.marker.setLngLat([
        from.lng + (to[0] - from.lng) * done,
        from.lat + (to[1] - from.lat) * done,
      ]);
      if (done < 1) item.frame = requestAnimationFrame(step);
    };
    item.frame = requestAnimationFrame(step);
  }

  protected tooFast = (vehicle: MapVehicle) =>
    vehicle.speedKmh > (this.data()?.speedLimitKmh ?? Infinity);

  protected choose(vehicle: MapVehicle): void {
    this.chosen.set(vehicle.id);
    this.view()?.flyTo({
      center: [vehicle.longitude, vehicle.latitude],
      zoom: Math.max(12, this.view()!.getZoom()),
    });
  }

  protected showAll(): void {
    this.chosen.set(null);
    const vehicles = this.vehicles();
    if (!vehicles.length) return;
    const [x, y] = [vehicles.map((v) => v.longitude), vehicles.map((v) => v.latitude)];
    this.view()?.fitBounds(
      [
        [Math.min(...x), Math.min(...y)],
        [Math.max(...x), Math.max(...y)],
      ],
      { padding: 70, maxZoom: 13 },
    );
  }

  protected async saveZone(): Promise<void> {
    const corners = this.drawing()!;
    if (
      await this.say.after(
        this.api.post(this.office.api('zones'), { name: this.zoneName().trim(), corners }),
        this.t('Zone ajoutée.', 'Area added.'),
      )
    ) {
      this.drawing.set(null);
      this.resource.reload();
    }
  }

  protected async removeZone(zone: GeofenceDto): Promise<void> {
    const yes = await this.ask.confirm({
      title: `${this.t('Retirer la zone', 'Remove the area')} « ${zone.name} » ?`,
      text: this.t(
        'Les voitures qui en sortent ne donneront plus d’alerte.',
        'Cars leaving it will no longer raise an alert.',
      ),
      yes: this.t('Retirer', 'Remove'),
      serious: true,
    });
    if (yes && (await this.say.after(this.api.delete(this.office.api(`zones/${zone.id}`)))))
      this.resource.reload();
  }
}

/** The sheet of the map library, served by the application itself. */
function addStyle(): Promise<void> {
  if (document.getElementById('maplibre-style')) return Promise.resolve();
  return new Promise((resolve) => {
    const link = Object.assign(document.createElement('link'), {
      id: 'maplibre-style',
      rel: 'stylesheet',
      href: 'maplibre/maplibre-gl.css',
    });
    link.onload = link.onerror = () => resolve();
    document.head.append(link);
  });
}
