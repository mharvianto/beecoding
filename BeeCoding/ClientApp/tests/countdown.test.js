import { describe, it, expect } from 'vitest';
import { parseUtc, secondsLeft, formatLeft, levelFor } from '../src/lib/countdown';

describe('countdown', () => {
  it('reads a time without a zone as UTC', () => {
    expect(parseUtc('2026-12-11T10:00:00')).toBe(Date.parse('2026-12-11T10:00:00Z'));
    expect(parseUtc('2026-12-11T10:00:00Z')).toBe(Date.parse('2026-12-11T10:00:00Z'));
  });
  it('counts against the server clock, not the browser clock', () => {
    const closes = '2026-12-11T10:00:00Z';
    const browserNow = Date.parse('2026-12-11T09:00:00Z');
    const serverAhead = 30 * 60 * 1000;   // the browser is half an hour slow
    expect(secondsLeft(closes, 0, browserNow)).toBe(3600);
    expect(secondsLeft(closes, serverAhead, browserNow)).toBe(1800);
    expect(secondsLeft(closes, 0, Date.parse('2026-12-11T11:00:00Z'))).toBe(0);   // never negative
  });
  it('formats and grades the time left', () => {
    expect(formatLeft(750)).toBe('12:30');
    expect(formatLeft(3905)).toBe('1:05:05');
    expect([3600, 600, 61, 60, 0].map(levelFor)).toEqual(['calm', 'soon', 'soon', 'urgent', 'over']);
  });
});
