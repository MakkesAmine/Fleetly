/** Winter sky of Tunis, hour by hour: top, middle and horizon. */
const SKY: [hour: number, top: string, middle: string, horizon: string][] = [
  [0, '06222b', '0b3b46', '14505d'],
  [6, '0e3a4a', '2b5d70', 'a77f86'],
  [6.5, '1b4a5c', '44697b', 'e0a08c'],
  [7, '8cc6dc', 'ffd0b5', 'ffb996'],
  [8.5, '6cc6f0', 'bde6f6', 'ffe9d6'],
  [12, '35b4f2', '9bdcf8', 'e3f6fd'],
  [16, '4fb9ee', 'bfe3f0', 'ffe3c8'],
  [17, '8cc0de', 'ffc7a6', 'ff9f7a'],
  [17.5, '8fb0cc', 'ffb79a', 'f58c6c'],
  [18, '123f50', '3a6376', 'c27a6e'],
  [19, '0b3240', '14505d', '3b6672'],
  [24, '06222b', '0b3b46', '14505d'],
];

export interface Sky {
  top: string;
  middle: string;
  horizon: string;
  /** 0 in full day, 1 at night. */
  night: number;
  /** Text on the sky: dark by day, white at night. */
  ink: string;
  sun: { left: number; top: number; visible: boolean };
  moon: { left: number; top: number; visible: boolean };
}

const clamp = (value: number) => Math.min(1, Math.max(0, value));

function mix(a: string, b: string, part: number): string {
  const channel = (at: number) =>
    Math.round(
      parseInt(a.slice(at, at + 2), 16) * (1 - part) + parseInt(b.slice(at, at + 2), 16) * part,
    )
      .toString(16)
      .padStart(2, '0');
  return `#${channel(0)}${channel(2)}${channel(4)}`;
}

export function skyAt(hour: number): Sky {
  const next = Math.max(
    1,
    SKY.findIndex(([h]) => h >= hour),
  );
  const [a, b] = [SKY[next - 1], SKY[next]];
  const part = (hour - a[0]) / (b[0] - a[0]);
  const day = (hour - 7) / 10.5;
  const night = ((hour < 12 ? hour + 24 : hour) - 17.8) / 13.2;
  return {
    top: mix(a[1], b[1], part),
    middle: mix(a[2], b[2], part),
    horizon: mix(a[3], b[3], part),
    night: hour < 12 ? clamp((7.2 - hour) / 1.2) : clamp((hour - 17.2) / 1.2),
    ink: hour < 6.75 || hour > 17.75 ? '#ffffff' : '#0b3b46',
    sun: {
      left: 50 + day * 44,
      top: 64 - Math.sin(Math.PI * clamp(day)) * 46,
      visible: day > -0.03 && day < 1.03,
    },
    moon: {
      left: 54 + night * 40,
      top: 46 - Math.sin(Math.PI * clamp(night)) * 30,
      visible: night > 0 && night < 1,
    },
  };
}
