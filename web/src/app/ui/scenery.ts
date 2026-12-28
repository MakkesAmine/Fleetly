// The side of the road, drawn once: lime-washed houses with blue doors, then palms, agaves and street lamps.
// The same seed gives the same village at every visit.
let seed = 7;
const random = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
const n = (value: number) => Math.round(value * 10) / 10;

export const STARS = Array.from({ length: 70 }, () => ({
  x: n(random() * 1000),
  y: n(random() * 260),
  r: n(0.6 + random() * 1.3),
  opacity: n(0.4 + random() * 0.6),
}));

// Small clouds of a fine day, far ones first
export const CLOUDS = Array.from({ length: 7 }, (_, index) => ({
  x: n(index * 230 + random() * 120),
  y: n(8 + random() * 92),
  size: n(0.55 + random() * 0.75),
}));
export const CLOUD =
  'M22 58a17 17 0 0 1 3-34 27 27 0 0 1 50-11 21 21 0 0 1 36 12 17 17 0 0 1 5 33Z';

export interface House {
  wall: string;
  shade: string;
  dome: string | null;
  door: string;
  windows: { x: number; y: number }[];
}

export const HOUSES: House[] = [];
for (let x = 40; x < 1330;) {
  const width = 44 + random() * 50;
  const height = 36 + random() * 46;
  const ground = 134 - Math.sin((x / 1400) * Math.PI) * 20;
  if (random() < 0.2) {
    x += 60;
    continue;
  }
  const [foot, top] = [n(ground + 22), n(ground - height)];
  HOUSES.push({
    wall: `M${n(x)} ${foot}V${top}H${n(x + width)}V${foot}Z`,
    shade: `M${n(x + width * 0.72)} ${foot}V${top}H${n(x + width)}V${foot}Z`,
    dome:
      random() < 0.32
        ? `M${n(x + width * 0.18)} ${top}a${n(width * 0.28)} ${n(width * 0.28)} 0 0 1 ${n(width * 0.56)} 0Z`
        : null,
    door: `M${n(x + width * 0.14)} ${foot}v-20a7 7 0 0 1 14 0v20Z`,
    windows: [0, 1].map((k) => ({ x: n(x + width * 0.2 + k * 17), y: n(top + 13) })),
  });
  x += width + random() * 13 - 4;
}

const palm = (x: number, height: number) => ({
  heart: `${x + 5}px ${230 - height}px`,
  trunk: `M${x} 230C${x + 4} ${n(230 - height * 0.5)} ${x - 3} ${n(230 - height * 0.8)} ${x + 5} ${230 - height}`,
  leaves: [-155, -125, -95, -62, -30, 5, 185].map((angle) => {
    const [cos, sin] = [Math.cos((angle * Math.PI) / 180), Math.sin((angle * Math.PI) / 180)];
    const [X, Y, l] = [x + 5, 230 - height, 62];
    return `M${X} ${Y}Q${n(X + cos * l * 0.7)} ${n(Y + sin * l * 0.9 - 14)} ${n(X + cos * l)} ${n(Y + sin * l * 0.55 + 22)}Q${n(X + cos * l * 0.45)} ${n(Y + sin * l * 0.5 + 2)} ${X} ${Y}Z`;
  }),
});

export const PALMS = [palm(150, 128), palm(830, 112), palm(905, 140)];
export const AGAVES = [330, 1120, 1500].flatMap((x) =>
  [-70, -45, -20, 0, 20, 45, 70].map((angle) => {
    const radians = (angle * Math.PI) / 180;
    return `M${x - 5} 230L${n(x + Math.sin(radians) * 46)} ${n(230 - Math.cos(radians) * 50)}L${x + 5} 230Z`;
  }),
);
export const LAMPS = [560, 1270];
