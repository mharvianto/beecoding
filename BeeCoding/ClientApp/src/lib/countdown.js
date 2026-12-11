// Counting down to a group's close time. The browser's clock may be wrong (or changed), so the server sends its own "now" with the
// close time and the difference is applied to every reading. The server still refuses a late submit; this only shows the time.

/** An ISO time from the API as a millisecond instant. A time without a zone is UTC (SQLite drops the "Z"). */
export const parseUtc = (iso) => Date.parse(/[zZ]|[+-]\d\d:?\d\d$/.test(iso) ? iso : iso + 'Z');

/** Whole seconds left (never below 0). `offsetMs` = server now − browser now, taken when the page was loaded. */
export const secondsLeft = (closesAt, offsetMs, nowMs = Date.now()) => Math.max(0, Math.ceil((parseUtc(closesAt) - (nowMs + offsetMs)) / 1000));

/** "12:30", or "1:05:00" from an hour up. */
export function formatLeft(sec) {
  const h = Math.floor(sec / 3600), m = Math.floor((sec % 3600) / 60), s = sec % 60;
  const two = (n) => String(n).padStart(2, '0');
  return h > 0 ? `${h}:${two(m)}:${two(s)}` : `${two(m)}:${two(s)}`;
}

/** How loud the timer should be: 'calm', 'soon' (10 minutes), 'urgent' (1 minute), 'over'. */
export const levelFor = (sec) => (sec <= 0 ? 'over' : sec <= 60 ? 'urgent' : sec <= 600 ? 'soon' : 'calm');
