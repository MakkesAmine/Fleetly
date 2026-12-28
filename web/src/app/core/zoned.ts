/**
 * Days and hours are those of the agency, wherever the visitor is: a car picked up at 9:00 in Tunis
 * is picked up at 9:00 for someone who books from Montréal. The API only speaks UTC.
 */
export type Day = string; // 2027-01-14
export type Hour = string; // 09:30

const parts = new Map<string, Intl.DateTimeFormat>();

function partsOf(at: Date, zone: string) {
  let format = parts.get(zone);
  if (!format) {
    format = new Intl.DateTimeFormat('en-GB', {
      timeZone: zone,
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      hourCycle: 'h23',
    });
    parts.set(zone, format);
  }
  const found = Object.fromEntries(format.formatToParts(at).map((part) => [part.type, part.value]));
  return {
    day: `${found['year']}-${found['month']}-${found['day']}`,
    hour: `${found['hour']}:${found['minute']}`,
  };
}

export const localDay = (at: string | Date, zone: string): Day => partsOf(new Date(at), zone).day;
export const localHour = (at: string | Date, zone: string): Hour =>
  partsOf(new Date(at), zone).hour;

/** The instant when the clocks of the zone show this day and this hour. */
export function toInstant(day: Day, hour: Hour, zone: string): string {
  const wanted = Date.parse(`${day}T${hour}:00Z`);
  let instant = wanted;
  // Twice: the first guess may fall on the other side of a change of hour.
  for (let i = 0; i < 2; i++) {
    const seen = partsOf(new Date(instant), zone);
    instant += wanted - Date.parse(`${seen.day}T${seen.hour}:00Z`);
  }
  return new Date(instant).toISOString();
}

export const addDays = (day: Day, count: number): Day =>
  new Date(Date.parse(`${day}T00:00:00Z`) + count * 86_400_000).toISOString().slice(0, 10);

export const daysBetween = (from: Day, to: Day): number =>
  Math.round((Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / 86_400_000);

export const hourToNumber = (hour: Hour): number =>
  Number(hour.slice(0, 2)) + Number(hour.slice(3, 5)) / 60;

export const numberToHour = (value: number): Hour =>
  `${String(Math.floor(value)).padStart(2, '0')}:${String(Math.round((value % 1) * 60)).padStart(2, '0')}`;
