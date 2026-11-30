<script setup>
import { FIRST_TITLE } from '../lib/firstProblem';
import { useAuth } from '../stores/auth';
import { tr } from '../lib/i18n';
import Icon from '../components/Icon.vue';
import { ref, computed, onMounted, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api } from '../lib/api';
import { useProgress } from '../stores/progress';
import { langLabel } from '../lib/templates';
import LevelBadge from '../components/LevelBadge.vue';
import VerdictBadge from '../components/VerdictBadge.vue';

const route = useRoute();
const router = useRouter();
const progress = useProgress();
const auth = useAuth();
const items = ref([]);
const loaded = ref(false);   // "No problems." must not flash before the first answer
// Search text, level, status, sort and page all live in the URL query so a search is
// bookmarkable/shareable and survives a refresh or the back button.
const q = ref(route.query.q ? String(route.query.q) : '');
const level = ref(route.query.level ? String(route.query.level) : '');
const status = ref(route.query.status ? String(route.query.status) : '');
const sort = ref(route.query.sort ? String(route.query.sort) : '');
const error = ref('');

const LAST_QUERY_KEY = 'beecoding.practice.lastQuery';
function loadLastQuery() {
  try { return JSON.parse(localStorage.getItem(LAST_QUERY_KEY) || 'null'); }
  catch { return null; }
}
function saveLastQuery() {
  try {
    localStorage.setItem(LAST_QUERY_KEY, JSON.stringify({
      q: q.value.trim(), level: level.value, status: status.value, sort: sort.value, page: page.value,
    }));
  } catch { /* quota exceeded / private mode — nothing we can do */ }
}

const page = ref(route.query.page ? Math.max(1, Number(route.query.page) || 1) : 1);
const pageSize = ref(25);
const total = ref(0);
const solvedTotal = ref(0);
// "You might be looking for": by-meaning guesses, asked only when a typed search finds little (the server returns none if the model is off).
const suggestions = ref([]);
let suggestSeq = 0;
async function loadSuggestions() {
  const seq = ++suggestSeq;
  suggestions.value = [];
  const text = q.value.trim();
  if (text.length < 3 || total.value >= 3) return;
  try {
    const p = new URLSearchParams({ q: text });
    if (level.value) p.set('level', level.value);
    const r = await api.get(`/api/practice/suggest?${p}`);
    if (seq === suggestSeq) suggestions.value = (r ?? []).filter((s) => !items.value.some((i) => i.id === s.id));   // a slow answer for an older search must not land on a newer one
  } catch { /* optional */ }
}

const guide = ref({ topics: [], recommended: [], source: 'heuristic', aiAvailable: false });
const showAllTopics = ref(false);
const guideLoaded = ref(false);   // the tour waits for this, so the recommendations are on screen when it starts
const aiBusy = ref(false);
const aiElapsed = ref(0);
let aiTimer = null;
const shownTopics = computed(() =>
  showAllTopics.value ? guide.value.topics : guide.value.topics.slice(0, 6));

async function loadGuide(useAi = false) {
  if (useAi) {
    aiBusy.value = true;
    aiElapsed.value = 0;
    clearInterval(aiTimer);
    aiTimer = setInterval(() => { aiElapsed.value += 1; }, 1000);
  }
  try {
    guide.value = await api.get('/api/practice/guide' + (useAi ? '?ai=true' : ''));
  } catch { /* non-critical */ }
  finally {
    guideLoaded.value = true;
    aiBusy.value = false;
    clearInterval(aiTimer);
    aiTimer = null;
  }
}

function searchTopic(tag) {
  q.value = tag;
  search();
}

const totalPages = computed(() => Math.max(1, Math.ceil(total.value / pageSize.value)));

async function load() {
  error.value = '';
  try {
    const p = new URLSearchParams();
    if (q.value.trim()) p.set('q', q.value.trim());
    if (level.value) p.set('level', level.value);
    if (status.value) p.set('status', status.value);
    if (sort.value) p.set('sort', sort.value);
    p.set('page', page.value);
    p.set('pageSize', pageSize.value);
    const res = await api.get(`/api/practice?${p}`);
    items.value = res.items ?? [];
    total.value = res.total ?? 0;
    solvedTotal.value = res.solved ?? 0;
    page.value = res.page ?? 1;   // server clamps into range
    loadSuggestions();
  } catch (e) { error.value = e.message; }
  finally { loaded.value = true; }
}

function syncUrl() {
  const query = {};
  if (q.value.trim()) query.q = q.value.trim();
  if (level.value) query.level = level.value;
  if (status.value) query.status = status.value;
  if (sort.value) query.sort = sort.value;
  if (page.value > 1) query.page = String(page.value);
  router.replace({ query });
  saveLastQuery();
}

// filter change -> back to first page
function search() { page.value = 1; syncUrl(); load(); }

// Anything other than the default view (search text, level, status, sort)?
const hasFilters = computed(() => !!(q.value.trim() || level.value || status.value || sort.value));
// Back to the default view; syncUrl() also updates the remembered "last query", so the next bare /practice starts clean too.
function clearFilters() {
  q.value = ''; level.value = ''; status.value = ''; sort.value = '';
  search();
}
function go(n) {
  const t = Math.min(Math.max(1, n), totalPages.value);
  if (t !== page.value) { page.value = t; syncUrl(); load(); }
}

// Back/forward navigation changes route.query without going through search()/go() —
// the equality check also stops this from re-firing right after our own syncUrl() call.
watch(() => route.query, (query) => {
  const newQ = query.q ? String(query.q) : '';
  const newLevel = query.level ? String(query.level) : '';
  const newStatus = query.status ? String(query.status) : '';
  const newSort = query.sort ? String(query.sort) : '';
  const newPage = query.page ? Math.max(1, Number(query.page) || 1) : 1;
  if (newQ === q.value && newLevel === level.value && newStatus === status.value
      && newSort === sort.value && newPage === page.value) return;
  q.value = newQ;
  level.value = newLevel;
  status.value = newStatus;
  sort.value = newSort;
  page.value = newPage;
  load();
});

// A student who has never solved anything (no XP, boards included) is offered the guided "Halo Dunia".
const first = ref(null);
const firstChecked = ref(false);
async function loadFirst() {
  try {
    await progress.refresh();
    if (auth.user?.role !== 'Student' || !progress.ready || progress.xp > 0) return;
    const res = await api.get(`/api/practice?q=${encodeURIComponent(FIRST_TITLE)}&pageSize=20`);
    first.value = (res.items || []).find((p) => p.title === FIRST_TITLE && !p.solved) || null;
  } catch { /* the offer is optional */ }
  finally { firstChecked.value = true; }
}
onMounted(() => {
  // A bare /practice open (no query at all) restores the last filters/sort/page used —
  // a shared/bookmarked link with its own query always wins and is left untouched.
  if (!Object.keys(route.query).length) {
    const saved = loadLastQuery();
    if (saved) {
      q.value = saved.q || '';
      level.value = saved.level || '';
      status.value = saved.status || '';
      sort.value = saved.sort || '';
      page.value = saved.page || 1;
      syncUrl();
    }
  }
  load(); loadGuide(); loadFirst();
});
</script>

<template>
  <div class="max-w-7xl mx-auto px-4 py-6 sm:py-8">
    <div class="flex items-baseline justify-between gap-x-3 gap-y-1 flex-wrap mb-1">
      <h1 class="text-xl font-bold">{{ tr('Practice') }}</h1>
      <div class="text-sm text-slate-500 dark:text-slate-400">
        <span v-if="progress.streak > 0"><Icon name="flame" /> {{ tr('{n}-day streak', { n: progress.streak }) }} ·</span>
        {{ tr('Lv {lv} · {xp} XP · {next} XP to next level', { lv: progress.level, xp: progress.xp, next: progress.toNext }) }}
      </div>
    </div>
    <p class="text-sm text-slate-500 dark:text-slate-400 mb-4">
      {{ tr('Solve anything from the public problem bank, independent of any class board. Your first full solve of a problem earns XP (Easy 10 · Medium 20 · Hard 40).') }}
    </p>

    <div v-if="first" data-tour="pr-first" class="mb-5 flex flex-wrap items-center gap-3 rounded-xl border border-amber-300 dark:border-amber-500/40 bg-amber-50 dark:bg-amber-500/10 p-4">
      <p class="flex-1 min-w-48 text-sm"><span class="block font-semibold">{{ tr('New to programming?') }}</span>{{ tr('Write your first program with step-by-step help.') }}</p>
      <RouterLink :to="{ path: `/practice/${first.slug}`, query: { guide: 'first' } }" class="bg-amber-500 hover:bg-amber-400 text-slate-900 rounded-lg px-4 py-2 text-sm font-semibold">
        {{ tr('Solve your first problem') }}
      </RouterLink>
    </div>

    <!-- what to do next -->
    <div v-if="guide.recommended.length" data-tour="pr-pick" class="mb-5">
      <div class="flex items-center gap-2 mb-2">
        <h2 class="text-sm font-semibold text-slate-500 dark:text-slate-400">{{ tr('Recommended for you') }}</h2>
        <span v-if="guide.source === 'ai'" class="text-[11px] px-1.5 py-0.5 rounded bg-violet-100 text-violet-700 dark:bg-violet-500/15 dark:text-violet-300"><Icon name="sparkles" /> {{ tr('AI-picked') }}</span>
        <span class="ml-auto"></span>
        <button v-if="guide.aiAvailable && guide.source !== 'ai'" @click="loadGuide(true)" :disabled="aiBusy"
                class="text-xs text-violet-600 dark:text-violet-400 disabled:opacity-50">
          <template v-if="aiBusy">{{ tr('Thinking… {n}s', { n: aiElapsed }) }}</template><template v-else><Icon name="sparkles" /> {{ tr('Let AI pick') }}</template>
        </button>
        <button v-else-if="guide.source === 'ai'" @click="loadGuide(false)"
                class="text-xs text-slate-500 dark:text-slate-400 hover:text-slate-600">{{ tr('use heuristic') }}</button>
      </div>
      <div class="grid gap-2 sm:grid-cols-3">
        <RouterLink v-for="r in guide.recommended" :key="r.id" :to="`/practice/${r.slug}`"
                    class="border border-amber-200 dark:border-amber-500/30 bg-amber-50/50 dark:bg-amber-500/5 rounded-xl p-3
                           hover:border-amber-400 dark:hover:border-amber-500/60 flex flex-col gap-1">
          <div class="flex items-center gap-2">
            <span class="text-sm font-medium truncate flex-1">{{ r.title }}</span>
            <LevelBadge :level="r.level" />
          </div>
          <span class="text-[11px] text-amber-700 dark:text-amber-400">{{ tr(r.reason) }}</span>
          <span v-if="r.tags" class="text-[11px] text-slate-500 dark:text-slate-400 truncate">{{ r.tags }}</span>
        </RouterLink>
      </div>
    </div>

    <!-- topic progress -->
    <div v-if="guide.topics.length" data-tour="pr-topics" class="mb-5">
      <div class="flex items-center justify-between mb-2">
        <h2 class="text-sm font-semibold text-slate-500 dark:text-slate-400">{{ tr('Your topics') }}</h2>
        <button v-if="guide.topics.length > 6" @click="showAllTopics = !showAllTopics"
                class="text-xs text-amber-700 dark:text-amber-400">
          {{ showAllTopics ? tr('Show less') : tr('Show all ({n})', { n: guide.topics.length }) }}
        </button>
      </div>
      <div class="grid gap-x-6 gap-y-2 sm:grid-cols-2">
        <button v-for="t in shownTopics" :key="t.tag" type="button" @click="searchTopic(t.tag)"
                class="flex items-center gap-2 text-xs text-left hover:text-amber-600 dark:hover:text-amber-400 group"
                :title="tr('Search problems tagged \'{tag}\'', { tag: t.tag })">
          <span class="w-24 shrink-0 truncate text-slate-500 dark:text-slate-400 group-hover:text-amber-600 dark:group-hover:text-amber-400 group-hover:underline">{{ t.tag }}</span>
          <span class="flex-1 h-1.5 rounded-full bg-slate-200 dark:bg-slate-700 overflow-hidden">
            <span class="block h-full bg-amber-400" :style="{ width: (t.total ? t.solved / t.total * 100 : 0) + '%' }"></span>
          </span>
          <span class="w-12 shrink-0 text-right tabular-nums text-slate-500 dark:text-slate-400">{{ t.solved }}/{{ t.total }}</span>
        </button>
      </div>
    </div>

    <div :data-tour="loaded && guideLoaded && firstChecked ? 'pr-filters' : null" class="flex gap-2 mb-4 flex-wrap">
      <input v-model="q" @keyup.enter="search" :placeholder="tr('Search title or tag…')" :aria-label="tr('Search title or tag…')"
             class="flex-1 min-w-48 border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-2 text-sm" />
      <select v-model="level" @change="search"
              class="border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-2 text-sm" :aria-label="tr('All levels')">
        <option value="">{{ tr('All levels') }}</option>
        <option>{{ tr('Easy') }}</option><option>{{ tr('Medium') }}</option><option>{{ tr('Hard') }}</option>
      </select>
      <select v-model="status" @change="search"
              class="border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-2 text-sm" :aria-label="tr('All statuses')">
        <option value="">{{ tr('All statuses') }}</option>
        <option value="unsolved">{{ tr('Unsolved') }}</option>
        <option value="attempted">{{ tr('Attempted') }}</option>
        <option value="solved">{{ tr('Solved') }}</option>
      </select>
      <select v-model="sort" @change="search"
              class="border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-2 text-sm" :aria-label="tr('Sort: default')">
        <option value="">{{ tr('Sort: default') }}</option>
        <option value="likes">{{ tr('Most liked') }}</option>
        <option value="submissions">{{ tr('Most submissions') }}</option>
        <option value="acrate">{{ tr('Highest AC rate') }}</option>
        <option value="acrate_asc">{{ tr('Lowest AC rate') }}</option>
      </select>
      <button @click="search" class="text-sm bg-slate-800 dark:bg-slate-700 text-white rounded-lg px-4">{{ tr('Search') }}</button>
      <button v-if="hasFilters" @click="clearFilters"
              class="text-sm border border-slate-300 dark:border-slate-700 text-slate-600 dark:text-slate-300 hover:bg-slate-100 dark:hover:bg-slate-800 rounded-lg px-3 py-2"
              :title="tr('Reset search, level, status and sort')">{{ tr('✕ Clear filters') }}</button>
    </div>

    <p v-if="error" role="alert" class="text-sm text-red-600 dark:text-red-400 mb-3">{{ tr(error) }}</p>
    <div class="flex items-center justify-between text-xs text-slate-500 dark:text-slate-400 mb-2">
      <span>{{ tr('{a} problems · {b} solved', { a: total, b: solvedTotal }) }}</span>
      <span v-if="total">
        {{ tr('Showing {a}–{b}', { a: (page - 1) * pageSize + 1, b: Math.min(page * pageSize, total) }) }}
      </span>
    </div>

    <div data-tour="pr-list" class="border border-slate-200 dark:border-slate-800 rounded-xl overflow-hidden divide-y divide-slate-100 dark:divide-slate-800">
      <RouterLink v-for="p in items" :key="p.id" :to="`/practice/${p.slug}`"
                  class="flex items-center gap-3 px-4 py-2.5 bg-white dark:bg-slate-900 hover:bg-slate-50 dark:hover:bg-slate-800/60">
        <span class="w-5 text-center">
          <span v-if="p.solved" class="text-emerald-500">✓</span>
          <span v-else-if="p.myVerdict !== 'None'" class="inline-block w-2 h-2 rounded-full bg-amber-400"></span>
        </span>
        <div class="flex-1 min-w-0">
          <span class="text-sm font-medium truncate block">{{ p.title }}</span>
          <span v-if="p.tags" class="md:hidden text-[11px] text-slate-500 dark:text-slate-400 truncate block">{{ p.tags }}</span>
          <span class="sm:hidden text-[11px] text-slate-500 dark:text-slate-400 truncate block">
            {{ p.submissionCount ? `${p.submissionCount} subs · ${Math.round(p.acRate * 100)}% AC` : tr('no attempts yet') }}
            <span v-if="p.likes" :class="p.liked ? 'text-rose-500' : ''"> · ♥ {{ p.likes }}</span>
          </span>
        </div>
        <VerdictBadge v-if="p.myVerdict !== 'None' && !p.solved" :verdict="p.myVerdict" small />
        <span v-if="p.tags" class="hidden md:block text-[11px] text-slate-500 dark:text-slate-400 truncate max-w-[14rem]">{{ p.tags }}</span>
        <span class="hidden sm:block text-[11px] text-slate-500 dark:text-slate-400 w-36 whitespace-nowrap text-right tabular-nums"
              :title="tr('{n} submission(s) across every user', { n: p.submissionCount })">
          {{ p.submissionCount ? `${p.submissionCount} subs · ${Math.round(p.acRate * 100)}% AC` : tr('no attempts yet') }}
        </span>
        <span class="hidden sm:block text-[11px] w-9 text-right tabular-nums" :class="p.liked ? 'text-rose-500' : 'text-slate-500 dark:text-slate-400'"
              :title="tr('{n} like(s)', { n: p.likes })">{{ p.likes ? `♥ ${p.likes}` : '' }}</span>
        <LevelBadge :level="p.level" />
        <span class="text-[11px] text-slate-500 dark:text-slate-400 w-10 text-right">{{ langLabel(p.allowedLanguages) }}</span>
      </RouterLink>
      <p v-if="!loaded" role="status" class="px-4 py-6 text-sm text-slate-500 dark:text-slate-400">{{ tr('Loading…') }}</p>
      <p v-else-if="!items.length" class="px-4 py-6 text-sm text-slate-500 dark:text-slate-400">{{ tr('No problems.') }}</p>
    </div>

    <div v-if="suggestions.length" class="mt-4">
      <h2 class="text-sm font-semibold text-slate-500 dark:text-slate-400 mb-2">{{ tr('You might be looking for') }}</h2>
      <div class="border border-slate-200 dark:border-slate-800 rounded-xl overflow-hidden divide-y divide-slate-100 dark:divide-slate-800">
        <RouterLink v-for="s in suggestions" :key="s.id" :to="`/practice/${s.slug}`"
                    class="flex items-center gap-3 px-4 py-2.5 bg-white dark:bg-slate-900 hover:bg-slate-50 dark:hover:bg-slate-800/60">
          <span class="flex-1 min-w-0 text-sm font-medium truncate">{{ s.title }}</span>
          <span v-if="s.tags" class="hidden md:block text-[11px] text-slate-500 dark:text-slate-400 truncate max-w-[14rem]">{{ s.tags }}</span>
          <LevelBadge :level="s.level" />
          <span class="text-[11px] text-slate-500 dark:text-slate-400 w-10 text-right">{{ langLabel(s.allowedLanguages) }}</span>
        </RouterLink>
      </div>
      <p class="text-[11px] text-slate-500 dark:text-slate-400 mt-1">{{ tr('Matched by meaning, so some may be off.') }}</p>
    </div>

    <div v-if="totalPages > 1" class="flex items-center justify-center gap-1 mt-4 text-sm">
      <button @click="go(1)" :disabled="page === 1"
              class="px-2 py-1 rounded-lg border border-slate-300 dark:border-slate-700 disabled:opacity-40">«</button>
      <button @click="go(page - 1)" :disabled="page === 1"
              class="px-3 py-1 rounded-lg border border-slate-300 dark:border-slate-700 disabled:opacity-40">{{ tr('Prev') }}</button>
      <span class="px-3 text-slate-500 dark:text-slate-400">{{ tr('Page {a} / {b}', { a: page, b: totalPages }) }}</span>
      <button @click="go(page + 1)" :disabled="page === totalPages"
              class="px-3 py-1 rounded-lg border border-slate-300 dark:border-slate-700 disabled:opacity-40">{{ tr('Next') }}</button>
      <button @click="go(totalPages)" :disabled="page === totalPages"
              class="px-2 py-1 rounded-lg border border-slate-300 dark:border-slate-700 disabled:opacity-40">»</button>
    </div>
  </div>
</template>
