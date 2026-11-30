import { expect, test } from 'vitest';
import { attentionFrom, statusTiles, todayTiles, LONG_QUEUE } from '../src/lib/adminAttention';

const calm = () => ({
  dashboard: { pendingAiReview: 0 }, system: { databaseOk: true, redisConfigured: false, redisConnected: null, bwrapUsable: true, judgeQueueBackend: 'in-process', lspEnabled: false },
  latency: { unfinished: 0, pendingNow: LONG_QUEUE, total: 3, p95Seconds: 1.2 }, ai: { paused: false }, reports: { openTotal: 0 },
});

test('a calm platform has nothing to do', () => {
  expect(attentionFrom(calm())).toEqual({ items: [], unknown: false });
  expect(statusTiles(calm()).map((t) => t.tone)).toEqual(['ok', 'ok', 'ok', '', '']);
});

test('each problem is listed, urgent ones first', () => {
  const s = calm();
  Object.assign(s.dashboard, { pendingAiReview: 2 }); Object.assign(s.system, { redisConfigured: true, redisConnected: false });
  Object.assign(s.latency, { unfinished: 1, pendingNow: LONG_QUEUE + 1 }); s.ai.paused = true; s.reports.openTotal = 4;
  const { items } = attentionFrom(s);
  expect(items.map((i) => i.key)).toEqual(['redis', 'stuck', 'queue', 'ai', 'review', 'reports']);
  expect(items.map((i) => i.urgent)).toEqual([true, true, true, false, false, false]);
});

test('a check that failed is unknown, not fine', () => {
  const s = { ...calm(), latency: null };
  expect(attentionFrom(s).unknown).toBe(true);
  expect(attentionFrom({}).unknown).toBe(true);
});

test('today beside a week ago; no submissions has no acceptance rate', () => {
  const tiles = todayTiles({ today: { activeUsers: 2, submissions: 3, accepted: 2 }, weekAgo: { activeUsers: 0, submissions: 0, accepted: 0 } });
  expect(tiles.map((t) => [t.value, t.before])).toEqual([[2, 0], [3, 0], ['67%', '—']]);
});
