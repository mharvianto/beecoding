<script setup>
// The admin landing tab: what needs action, how the system is doing, then the totals and charts.
import { tr } from '../lib/i18n';
import { ref, computed, onMounted, onBeforeUnmount } from 'vue';
import { useRouter } from 'vue-router';
import { api } from '../lib/api';
import { hasData } from '../lib/hasData';
import { tableView } from '../lib/tableView';
import { fmt, when, actionBadgeClass, shortDate } from '../lib/adminFormat';
import { attentionFrom, statusTiles, todayTiles } from '../lib/adminAttention';
import Icon from './Icon.vue';
import MiniLineChart from './MiniLineChart.vue';
import TopicBarChart from './TopicBarChart.vue';

const emit = defineEmits(['open']);   // switch the admin page to another tab
const router = useRouter();
const err = ref('');

// ---- dashboard: at-a-glance overview, the default landing tab ----
const dashboard = ref(null);
const topicStats = ref(null);
const ENGAGEMENT_GRANULARITY_KEY = 'beecoding.admin.engagementGranularity';
const AI_GRANULARITY_KEY = 'beecoding.admin.aiGranularity';
const engagementGranularity = ref(localStorage.getItem(ENGAGEMENT_GRANULARITY_KEY) || 'week');   // 'hour' | 'day' | 'week'
const engagementStats = ref(null);
const aiGranularity = ref(localStorage.getItem(AI_GRANULARITY_KEY) || 'week');                    // 'day' | 'week' — AiUsage has no finer data than a day
const aiEngagementStats = ref(null);

// What each check answered; null = it did not, which must not read as "all fine".
const status = ref(null);
const checkedAt = ref('');
const dashboardStale = ref(false);   // the totals on screen are older than the last check
const attention = computed(() => attentionFrom({ dashboard: dashboardStale.value ? null : dashboard.value, ...status.value }));
const today = ref(null);
const todayFailed = ref(false);
const clock = (d) => new Date(d.endsWith('Z') ? d : d + 'Z').toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
// Never keep yesterday's answer on screen as today's: a failed load clears it and says so.
async function loadToday() {
  today.value = await api.get('/api/admin-ui/dashboard/today').catch(() => null);
  todayFailed.value = !today.value;
}
const tiles = computed(() => statusTiles(status.value || {}));
function go(item) { if (item.tab) emit('open', item.tab); else router.push(item.path); }
async function loadStatus() {
  const get = (url) => api.get(url).catch(() => null);
  const [system, latency, ai, reports] = await Promise.all([
    get('/api/admin-ui/system-status'), get('/api/admin-ui/judge-latency?hours=24'),
    get('/api/admin-ui/ai-settings'), get('/api/problem-reports?status=Open&pageSize=1'),
  ]);
  status.value = { system, latency, ai, reports };
  checkedAt.value = new Date().toLocaleTimeString();
}

async function loadDashboard() {
  err.value = '';
  status.value = null;
  dashboard.value = null;
  dashboardStale.value = false;
  busy = true;
  try {
    const [d, topics] = await Promise.all([
      api.get('/api/admin-ui/dashboard'),
      api.get('/api/admin-ui/dashboard/topics?take=8'),
    ]);
    dashboard.value = d;
    topicStats.value = topics;
    await Promise.all([loadStatus(), loadToday(), loadEngagement(), loadAiEngagement()]);
  } catch (e) { err.value = e.message; await Promise.all([loadStatus(), loadToday()]); }
  finally { busy = false; }
}

function periodsFor(granularity) {
  return granularity === 'hour' ? 168 : granularity === 'day' ? 90 : 12;   // the server's own caps for hour/day
}
async function loadEngagement() {
  err.value = '';
  try {
    engagementStats.value = await api.get(
      `/api/admin-ui/dashboard/engagement?granularity=${engagementGranularity.value}&periods=${periodsFor(engagementGranularity.value)}`);
  } catch (e) { err.value = e.message; }
}
function setEngagementGranularity(g) {
  engagementGranularity.value = g;
  try { localStorage.setItem(ENGAGEMENT_GRANULARITY_KEY, g); } catch { /* ignore */ }
  loadEngagement();
}

async function loadAiEngagement() {
  err.value = '';
  try {
    aiEngagementStats.value = await api.get(
      `/api/admin-ui/dashboard/ai-engagement?granularity=${aiGranularity.value}&periods=${periodsFor(aiGranularity.value)}`);
  } catch (e) { err.value = e.message; }
}
function setAiGranularity(g) {
  aiGranularity.value = g;
  try { localStorage.setItem(AI_GRANULARITY_KEY, g); } catch { /* ignore */ }
  loadAiEngagement();
}

const shortHour = (s) => new Date(s).toLocaleTimeString(undefined, { hour: 'numeric' });
const engagementLabel = (s) => (engagementGranularity.value === 'hour' ? shortHour(s) : shortDate(s));

const activeUserPoints = () => (engagementStats.value || []).map((w) => ({ label: engagementLabel(w.periodStart), value: w.activeUsers }));
const submissionPoints = () => (engagementStats.value || []).map((w) => ({ label: engagementLabel(w.periodStart), value: w.submissions }));
const aiCallPoints = () => (aiEngagementStats.value || []).map((w) => ({ label: shortDate(w.periodStart), value: w.calls }));
const aiTokenPoints = () => (aiEngagementStats.value || []).map((w) => ({ label: shortDate(w.periodStart), value: w.totalTokens }));
const topicBarItems = () => (topicStats.value || []).map((t) => ({ label: t.tag, value: t.attempts, rate: t.acceptRate }));

// Every minute while the tab is in front: the action list, status, today and the counts, without blanking the page.
// The charts and topics change slowly and wait for the refresh button.
const REFRESH_MS = 60_000;
let busy = false;
let timer = null;
let lastLive = Date.now();
async function refreshLive() {
  if (busy || document.visibilityState !== 'visible') return;
  busy = true;
  try {
    const d = await api.get('/api/admin-ui/dashboard').catch(() => null);
    if (d) dashboard.value = d;
    dashboardStale.value = !d;
    await Promise.all([loadStatus(), loadToday()]);
    lastLive = Date.now();
  } finally { busy = false; }
}
function onVisible() { if (Date.now() - lastLive >= REFRESH_MS) refreshLive(); }

onMounted(() => {
  loadDashboard();
  timer = setInterval(refreshLive, REFRESH_MS);
  document.addEventListener('visibilitychange', onVisible);
});
onBeforeUnmount(() => { clearInterval(timer); document.removeEventListener('visibilitychange', onVisible); });
</script>

<template>
  <section class="space-y-5">
    <div class="flex items-center gap-3 text-xs text-slate-500 dark:text-slate-400">
      <button type="button" @click="loadDashboard" class="row-action-btn">{{ tr('↻ refresh') }}</button>
      <span v-if="checkedAt">{{ tr('Checked at {time} · refreshes every minute', { time: checkedAt }) }}</span>
    </div>
    <p v-if="err" role="alert" class="text-sm text-red-600 dark:text-red-400">{{ tr(err) }}</p>

    <div>
      <h2 class="font-semibold text-sm mb-2">{{ tr('Needs action') }}</h2>
      <p v-if="!status" role="status" class="text-sm text-slate-500 dark:text-slate-400">{{ tr('Loading…') }}</p>
      <template v-else>
        <ul class="space-y-2">
          <li v-for="i in attention.items" :key="i.key">
            <button type="button" @click="go(i)"
                    class="w-full flex items-center gap-2 text-left text-sm rounded-xl border px-4 py-2.5"
                    :class="i.urgent
                      ? 'border-rose-300 dark:border-rose-500/40 bg-rose-50 dark:bg-rose-500/10 text-rose-800 dark:text-rose-200'
                      : 'border-amber-300 dark:border-amber-500/40 bg-amber-50 dark:bg-amber-500/10 text-amber-900 dark:text-amber-200'">
              <Icon :name="i.urgent ? 'alert' : 'flag'" />
              <span class="flex-1">{{ tr(i.text, i.params) }}</span>
              <span aria-hidden="true">→</span>
            </button>
          </li>
        </ul>
        <p v-if="attention.unknown" class="mt-2 text-sm text-rose-700 dark:text-rose-300">{{ tr('Some checks did not answer, so this list may be incomplete. Refresh to try again.') }}</p>
        <p v-else-if="!attention.items.length" class="text-sm text-emerald-700 dark:text-emerald-300"><Icon name="check" /> {{ tr('Nothing needs action.') }}</p>
      </template>
    </div>

    <div v-if="status">
      <div class="flex items-center gap-2 mb-2">
        <h2 class="font-semibold text-sm">{{ tr('System status') }}</h2>
        <button type="button" @click="emit('open', 'reports')" class="row-action-btn">{{ tr('details') }}</button>
      </div>
      <dl class="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-5 gap-3">
        <div v-for="t in tiles" :key="t.label" class="border border-slate-200 dark:border-slate-800 rounded-xl px-4 py-3">
          <dt class="text-xs text-slate-500 dark:text-slate-400">{{ tr(t.label) }}</dt>
          <dd class="text-sm font-semibold mt-0.5"
              :class="{ 'text-emerald-700 dark:text-emerald-300': t.tone === 'ok', 'text-amber-700 dark:text-amber-300': t.tone === 'warn', 'text-rose-700 dark:text-rose-300': t.tone === 'bad' }">{{ tr(t.value, t.params) }}</dd>
          <dd v-if="t.note" class="text-[11px] text-slate-500 dark:text-slate-400 mt-0.5">{{ tr(t.note, t.params) }}</dd>
        </div>
      </dl>
    </div>

    <div v-if="today || todayFailed">
      <h2 class="font-semibold text-sm mb-2">{{ tr('Today') }}</h2>
      <p v-if="todayFailed" role="alert" class="text-sm text-rose-700 dark:text-rose-300">{{ tr('Today’s numbers could not be loaded.') }}</p>
      <dl v-else class="grid grid-cols-1 sm:grid-cols-3 gap-3">
        <div v-for="t in todayTiles(today)" :key="t.label" class="border border-slate-200 dark:border-slate-800 rounded-xl px-4 py-3">
          <dt class="text-xs text-slate-500 dark:text-slate-400">{{ tr(t.label) }}</dt>
          <dd class="text-2xl font-bold">{{ t.value }}</dd>
          <dd class="text-[11px] text-slate-500 dark:text-slate-400">{{ tr('Same hours a week ago: {n}', { n: t.before }) }}</dd>
        </div>
      </dl>
    </div>

    <div v-if="today">
      <h2 class="font-semibold text-sm mb-2">{{ tr('Busiest boards today') }}</h2>
      <p v-if="!today.boards.length" class="text-sm text-slate-500 dark:text-slate-400">{{ tr('No board submissions yet today.') }}</p>
      <ul v-else class="border border-slate-200 dark:border-slate-800 rounded-xl divide-y divide-slate-100 dark:divide-slate-800">
        <li v-for="b in today.boards" :key="b.slug">
          <RouterLink :to="`/boards/${b.slug}`" class="flex flex-wrap items-baseline gap-x-3 px-4 py-2.5 text-sm hover:bg-slate-50 dark:hover:bg-slate-800/60">
            <span class="font-medium flex-1 min-w-40 truncate">{{ b.title }}</span>
            <span class="text-xs text-slate-500 dark:text-slate-400 tabular-nums">
              {{ tr('{s} people · {n} submissions · {a} accepted · last {time}', { s: b.students, n: b.submissions, a: b.accepted, time: clock(b.lastAt) }) }}
            </span>
          </RouterLink>
        </li>
      </ul>
    </div>

    <h2 v-if="dashboard" class="font-semibold text-sm">{{ tr('All time') }}</h2>
    <div v-if="dashboard" class="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-4 gap-3">
      <button type="button" @click="emit('open', 'users')" class="text-left border border-slate-200 dark:border-slate-800 rounded-xl p-4 hover:border-slate-300 dark:hover:border-slate-700">
        <div class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Users') }}</div>
        <div class="text-2xl font-bold">{{ fmt(dashboard.totalUsers) }}</div>
        <div class="text-[11px] text-slate-500 dark:text-slate-400 mt-0.5">
          {{ tr('{t} teacher · {s} student · {a} admin', { t: dashboard.teacherCount, s: dashboard.studentCount, a: dashboard.adminCount }) }}
        </div>
      </button>

      <button type="button" @click="emit('open', 'boards')" class="text-left border border-slate-200 dark:border-slate-800 rounded-xl p-4 hover:border-slate-300 dark:hover:border-slate-700">
        <div class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Boards') }}</div>
        <div class="text-2xl font-bold">{{ fmt(dashboard.totalBoards) }}</div>
      </button>

      <button type="button" @click="emit('open', 'problems')" class="text-left border border-slate-200 dark:border-slate-800 rounded-xl p-4 hover:border-slate-300 dark:hover:border-slate-700">
        <div class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Problems') }}</div>
        <div class="text-2xl font-bold">{{ fmt(dashboard.totalProblems + dashboard.totalBankProblems) }}</div>
        <div class="text-[11px] text-slate-500 dark:text-slate-400 mt-0.5">
          {{ tr('{a} on boards · {b} in bank', { a: fmt(dashboard.totalProblems), b: fmt(dashboard.totalBankProblems) }) }}
        </div>
      </button>

      <button type="button" @click="emit('open', 'submissions')" class="text-left border border-slate-200 dark:border-slate-800 rounded-xl p-4 hover:border-slate-300 dark:hover:border-slate-700">
        <div class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Submissions') }}</div>
        <div class="text-2xl font-bold">{{ fmt(dashboard.totalSubmissions) }}</div>
        <div class="text-[11px] text-slate-500 dark:text-slate-400 mt-0.5">
          {{ tr('{n}% accepted', { n: dashboard.totalSubmissions ? Math.round(100 * dashboard.acceptedSubmissions / dashboard.totalSubmissions) : 0 }) }}
        </div>
      </button>

      <button type="button" @click="emit('open', 'review')" class="text-left border border-slate-200 dark:border-slate-800 rounded-xl p-4 hover:border-slate-300 dark:hover:border-slate-700">
        <div class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Pending problem review') }}</div>
        <div class="text-2xl font-bold">{{ fmt(dashboard.pendingAiReview) }}</div>
      </button>

      <button type="button" @click="emit('open', 'trash')" class="text-left border border-slate-200 dark:border-slate-800 rounded-xl p-4 hover:border-slate-300 dark:hover:border-slate-700">
        <div class="text-xs text-slate-500 dark:text-slate-400">{{ tr('In trash') }}</div>
        <div class="text-2xl font-bold">{{ fmt(dashboard.trashCount) }}</div>
      </button>

      <button type="button" @click="emit('open', 'ai')" class="text-left border border-slate-200 dark:border-slate-800 rounded-xl p-4 hover:border-slate-300 dark:hover:border-slate-700">
        <div class="text-xs text-slate-500 dark:text-slate-400">{{ tr('AI calls today / this month') }}</div>
        <div class="text-2xl font-bold">{{ fmt(dashboard.aiToday.calls) }} / {{ fmt(dashboard.aiMonth.calls) }}</div>
        <div class="text-[11px] text-slate-500 dark:text-slate-400 mt-0.5">
          {{ tr('{a} / {b} tokens', { a: fmt(dashboard.aiToday.totalTokens), b: fmt(dashboard.aiMonth.totalTokens) }) }}
        </div>
      </button>
    </div>
    <p v-else-if="!dashboard" class="text-slate-500 dark:text-slate-400 text-sm">{{ tr('Loading…') }}</p>

    <div>
      <div class="flex items-center gap-2 mb-2">
        <h3 class="font-semibold text-sm">{{ tr('Engagement') }}</h3>
        <span class="ml-auto inline-flex rounded-lg border border-slate-300 dark:border-slate-700 overflow-hidden text-xs">
          <button v-for="g in [['hour', 'Hourly'], ['day', 'Daily'], ['week', 'Weekly']]" :key="g[0]"
                  @click="setEngagementGranularity(g[0])" class="px-2.5 py-1"
                  :class="engagementGranularity === g[0] ? 'bg-slate-800 text-white dark:bg-slate-600' : 'text-slate-500 dark:text-slate-400'">
            {{ tr(g[1]) }}
          </button>
        </span>
      </div>
      <div v-if="hasData(engagementStats)" class="grid grid-cols-1 sm:grid-cols-2 gap-3">
        <MiniLineChart :title="tr('Active users / {g}', { g: tr(engagementGranularity) })" :points="activeUserPoints()" />
        <MiniLineChart :title="tr('Submissions / {g}', { g: tr(engagementGranularity) })" :points="submissionPoints()" />
      </div>
      <p v-else-if="engagementStats" class="text-slate-500 dark:text-slate-400 text-sm">{{ tr('No activity in this window yet.') }}</p>
    </div>

    <div>
      <div class="flex items-center gap-2 mb-2">
        <h3 class="font-semibold text-sm">{{ tr('AI usage') }}</h3>
        <span class="ml-auto inline-flex rounded-lg border border-slate-300 dark:border-slate-700 overflow-hidden text-xs">
          <button v-for="g in [['day', 'Daily'], ['week', 'Weekly']]" :key="g[0]"
                  @click="setAiGranularity(g[0])" class="px-2.5 py-1"
                  :class="aiGranularity === g[0] ? 'bg-slate-800 text-white dark:bg-slate-600' : 'text-slate-500 dark:text-slate-400'">
            {{ tr(g[1]) }}
          </button>
        </span>
      </div>
      <div v-if="hasData(aiEngagementStats)" class="grid grid-cols-1 sm:grid-cols-2 gap-3">
        <MiniLineChart :title="tr('AI calls / {g}', { g: tr(aiGranularity) })" :points="aiCallPoints()" />
        <MiniLineChart :title="tr('AI tokens / {g}', { g: tr(aiGranularity) })" :points="aiTokenPoints()" />
      </div>
      <p v-else-if="aiEngagementStats" class="text-slate-500 dark:text-slate-400 text-sm">{{ tr('No AI usage yet.') }}</p>
    </div>

    <div v-if="topicStats">
      <h2 class="font-semibold text-sm mb-1.5">{{ tr('Top topics by attempts') }}</h2>
      <TopicBarChart :items="topicBarItems()" />
    </div>

    <div v-if="dashboard">
      <div class="flex items-center gap-2 mb-1.5">
        <h2 class="font-semibold text-sm">{{ tr('Recent activity') }}</h2>
        <button @click="emit('open', 'audit')" class="row-action-btn">{{ tr('view all') }}</button>
      </div>
      <!-- mobile: cards -->
      <div v-if="tableView === 'card'" class="space-y-2">
        <div v-for="r in dashboard.recentActivity" :key="r.id" class="border border-slate-200 dark:border-slate-800 rounded-xl p-3">
          <div class="flex items-center justify-between gap-2 mb-1">
            <span class="text-[11px] px-1.5 py-0.5 rounded-full whitespace-nowrap" :class="actionBadgeClass(r.action)">{{ r.action }}</span>
            <span class="text-[11px] text-slate-500 dark:text-slate-400 whitespace-nowrap">{{ when(r.createdAt) }}</span>
          </div>
          <div class="text-xs">{{ r.actorEmail }}</div>
          <div class="text-[11px] text-slate-500 dark:text-slate-400 mt-0.5">{{ r.targetType }} · {{ r.targetLabel }}</div>
        </div>
        <p v-if="!dashboard.recentActivity.length" class="text-slate-500 dark:text-slate-400 text-sm">{{ tr('No activity yet.') }}</p>
      </div>

      <!-- desktop: table -->
      <div v-if="tableView === 'table'" class="overflow-x-auto">
        <table class="w-full text-sm">
          <tbody class="[&_td]:py-1.5 [&_td]:pr-3">
            <tr v-for="r in dashboard.recentActivity" :key="r.id" class="border-b border-slate-100 dark:border-slate-800/60">
              <td class="text-[11px] text-slate-500 dark:text-slate-400 whitespace-nowrap">{{ when(r.createdAt) }}</td>
              <td class="text-[11px]">{{ r.actorEmail }}</td>
              <td><span class="text-[11px] px-1.5 py-0.5 rounded-full whitespace-nowrap" :class="actionBadgeClass(r.action)">{{ r.action }}</span></td>
              <td class="text-[11px]">{{ r.targetType }} · {{ r.targetLabel }}</td>
            </tr>
            <tr v-if="!dashboard.recentActivity.length"><td colspan="4" class="text-slate-500 dark:text-slate-400 py-3">{{ tr('No activity yet.') }}</td></tr>
          </tbody>
        </table>
      </div>
    </div>
  </section>
</template>
