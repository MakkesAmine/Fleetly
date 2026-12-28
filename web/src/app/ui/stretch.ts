/** Letters widen with the length of a rental, like the road. Returns a CSS font-stretch value. */
export function stretchForDays(days: number): string {
  return `${Math.min(142, 56 + Math.max(0, days) * 7)}%`;
}
