// What the admin dashboard says needs action, from the answers of five existing endpoints. A null answer means that check
// failed: it is reported as unknown, never as "fine".
export const LONG_QUEUE = 20;   // judge jobs waiting: more than a class's worth of simultaneous submits

export function attentionFrom({ dashboard, system, latency, ai, reports }) {
  const items = [];
  const add = (key, text, n, to, urgent = false) => items.push({ key, text, params: { n }, ...to, urgent });
  if (system && !system.databaseOk) add('db', 'The database cannot be reached.', 0, { tab: 'reports' }, true);
  if (system?.redisConfigured && !system.redisConnected) add('redis', 'Redis is disconnected.', 0, { tab: 'reports' }, true);
  if (latency?.unfinished > 0) add('stuck', 'Submissions waiting for more than 2 minutes: {n}', latency.unfinished, { tab: 'reports' }, true);
  if (latency?.pendingNow > LONG_QUEUE) add('queue', 'The judge queue is long: {n} waiting', latency.pendingNow, { tab: 'reports' }, true);
  if (ai?.paused) add('ai', 'AI is paused for the whole platform.', 0, { tab: 'ai' });
  if (dashboard?.pendingAiReview > 0) add('review', 'Problems waiting for review: {n}', dashboard.pendingAiReview, { tab: 'review' });
  if (reports?.openTotal > 0) add('reports', 'Open problem reports: {n}', reports.openTotal, { path: '/reports/problems' });
  return { items, unknown: [dashboard, system, latency, ai, reports].some((x) => !x) };
}

/** The small status tiles. `value` and `note` are texts for tr(), filled from `params`. */
export function statusTiles({ system, latency }) {
  const tiles = [];
  if (system) {
    const remote = system.judgeQueueBackend === 'redis';
    tiles.push({ label: 'Judge sandbox', value: remote ? 'separate judge' : system.bwrapUsable ? 'bubblewrap' : 'rlimits only', tone: remote ? '' : system.bwrapUsable ? 'ok' : 'warn' });
  }
  if (latency) {
    tiles.push({ label: 'Judge time (p95, 24 h)', value: latency.total ? '{s} s' : 'no submissions', params: { s: latency.p95Seconds, n: latency.pendingNow },
      note: latency.pendingNow == null ? '' : '{n} waiting now', tone: !latency.total ? '' : latency.p95Seconds >= 30 ? 'bad' : latency.p95Seconds >= 10 ? 'warn' : 'ok' });
  }
  if (system) {
    tiles.push({ label: 'Database', value: system.databaseOk ? 'reachable' : 'unreachable', tone: system.databaseOk ? 'ok' : 'bad' });
    tiles.push({ label: 'Redis', value: !system.redisConfigured ? 'not used' : system.redisConnected ? 'connected' : 'disconnected', tone: !system.redisConfigured ? '' : system.redisConnected ? 'ok' : 'bad' });
    tiles.push({ label: 'IntelliSense', value: system.lspEnabled ? 'on' : 'off', params: { n: system.lspSharedSessions },
      note: system.lspEnabled && system.lspShared ? '{n} attached' : '', tone: '' });
  }
  return tiles;
}

/** Today's three numbers beside the same hours a week ago. No submissions has no acceptance rate: a dash, not 0%. */
export function todayTiles({ today, weekAgo }) {
  const rate = (w) => (w.submissions ? `${Math.round((100 * w.accepted) / w.submissions)}%` : '—');
  return [
    { label: 'Active users', value: today.activeUsers, before: weekAgo.activeUsers },
    { label: 'Submissions', value: today.submissions, before: weekAgo.submissions },
    { label: 'Acceptance rate', value: rate(today), before: rate(weekAgo) },
  ];
}
