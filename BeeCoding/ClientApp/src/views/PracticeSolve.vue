<script setup>
import { useRoute } from 'vue-router';
import { useConfirmDialog } from '../stores/confirmDialog';
import { tr } from '../lib/i18n';
import RunOutput from '../components/RunOutput.vue';
import Icon from '../components/Icon.vue';
import { ref, computed, watch, onMounted, onBeforeUnmount } from 'vue';
import { api } from '../lib/api';
import { useAuth } from '../stores/auth';
import { useProgress } from '../stores/progress';
import { useCelebrationToast } from '../stores/celebrationToast';
import { createBoardConnection } from '../lib/signalr';
import MonacoEditor from '../components/MonacoEditor.vue';
import VerdictBadge from '../components/VerdictBadge.vue';
import LevelBadge from '../components/LevelBadge.vue';
import ProblemFeedback from '../components/ProblemFeedback.vue';
import NextProblems from '../components/NextProblems.vue';
import FirstProblemGuide from '../components/FirstProblemGuide.vue';
import { FIRST_TITLE } from '../lib/firstProblem';
import EasierProblems from '../components/EasierProblems.vue';
import ContentGuard from '../components/ContentGuard.vue';
import StatementImage from '../components/StatementImage.vue';
import AiHint from '../components/AiHint.vue';
import SubmissionHistory from '../components/SubmissionHistory.vue';
import SplitPane from '../components/SplitPane.vue';
import ReducedMotionNotice from '../components/ReducedMotionNotice.vue';
import { CODE_TEMPLATES, isPristine, allowedLangs, langLabel } from '../lib/templates';
import { loadDraft, saveDraft, clearDraft, markDraftAccepted } from '../lib/draft';
import { celebrate } from '../lib/confetti';
import { alreadyCelebrated, markCelebrated } from '../lib/celebration';
import { localDayKey } from '../lib/localDay';
import { editorFontSize } from '../lib/editorFont';

const props = defineProps({ slug: { type: String, required: true } });
const route = useRoute();
const linkCopied = ref(false);
async function copyLink() {
  try { await navigator.clipboard.writeText(location.origin + location.pathname); linkCopied.value = true; setTimeout(() => { linkCopied.value = false; }, 1500); }
  catch { /* clipboard blocked: the address bar still has the link */ }
}
const auth = useAuth();
const progress = useProgress();
const celebrationToast = useCelebrationToast();

const problem = ref(null);
// internal id of the loaded problem — for API calls / SignalR that key by int id
const pid = computed(() => problem.value?.id);
const code = ref('');
const stdin = ref('');
const solveLang = ref('cpp');   // 'c' | 'cpp'

const langs = computed(() => allowedLangs(problem.value?.allowedLanguages));
const langNote = computed(() =>
  problem.value?.allowedLanguages ? langLabel(problem.value.allowedLanguages) : '');

function setLang(l) {
  if (l === solveLang.value || !langs.value.includes(l)) return;
  solveLang.value = l;
  if (isPristine(code.value)) code.value = CODE_TEMPLATES[l] || '';
  try { localStorage.setItem('beecoding.lang', l); } catch { /* ignore */ }
}

// local autosave so an accidental refresh doesn't wipe the editor
const draftScope = computed(() => `bank:${props.slug}`);
const restored = ref(false);
const restoredAt = ref('');
let saveTimer = null;
function saveDraftNow() {
  if (problem.value) saveDraft(auth.user?.id, draftScope.value, code.value, solveLang.value);
}
function useTemplate() {
  code.value = CODE_TEMPLATES[solveLang.value] || '';
  clearDraft(auth.user?.id, draftScope.value);
  restored.value = false;
}
const runOut = ref(null);
const running = ref(false);
const submitting = ref(false);
const submitCooldown = ref(0);   // seconds left before another submit is allowed
let submitCooldownTimer = null;
function startSubmitCooldown(seconds) {
  submitCooldown.value = Math.ceil(seconds);
  clearInterval(submitCooldownTimer);
  submitCooldownTimer = setInterval(() => {
    submitCooldown.value -= 1;
    if (submitCooldown.value <= 0) { submitCooldown.value = 0; clearInterval(submitCooldownTimer); }
  }, 1000);
}
const runCooldown = ref(0);   // seconds left before another run is allowed
let runCooldownTimer = null;
function startRunCooldown(seconds) {
  runCooldown.value = Math.ceil(seconds);
  clearInterval(runCooldownTimer);
  runCooldownTimer = setInterval(() => {
    runCooldown.value -= 1;
    if (runCooldown.value <= 0) { runCooldown.value = 0; clearInterval(runCooldownTimer); }
  }, 1000);
}
const submittingId = ref(null);
const testProgress = ref(null);   // { current, total } | null
const queuedAhead = ref(null);    // judge jobs waiting ahead of the one just submitted (null = unknown)
const submissions = ref([]);
const error = ref('');
let conn = null;

const aiChecked = ref(false);   // the page tour waits for the AI tutor to know whether it shows
const guideClosed = ref(false);
// set by the "first problem" button on the Practice page
const guiding = computed(() => route.query.guide === 'first' && problem.value?.title === FIRST_TITLE && !guideClosed.value);

async function load() {
  problem.value = await api.get(`/api/practice/${props.slug}`);
  let pref = null;
  try { pref = localStorage.getItem('beecoding.lang'); } catch { /* ignore */ }
  const allowed = allowedLangs(problem.value.allowedLanguages);
  solveLang.value = allowed.includes(pref) ? pref : allowed[0];
  code.value = CODE_TEMPLATES[solveLang.value] || '';

  const d = loadDraft(auth.user?.id, draftScope.value);
  if (d && d.code.trim() && !isPristine(d.code)) {
    code.value = d.code;
    if (d.lang === 'c' || d.lang === 'cpp') solveLang.value = d.lang;
    restored.value = true;
    restoredAt.value = new Date(d.ts).toLocaleString();
  }

  if (problem.value.sampleTests?.[0]) stdin.value = problem.value.sampleTests[0].stdin;
  await loadSubs();
  // Resume tracking a still-grading submission across a refresh/reopen — otherwise the
  // progress bar only ever shows up for the exact submit() call that started it.
  const latest = submissions.value[0];
  if (latest && latest.status !== 'Done') submittingId.value = latest.id;
  // Same for the submit cooldown — the server enforces it regardless, but without this the
  // button would look enabled for a few seconds after a reload right after submitting.
  if (latest) {
    const secondsSince = (Date.now() - new Date(latest.createdAt + (latest.createdAt.endsWith('Z') ? '' : 'Z')).getTime()) / 1000;
    if (secondsSince < 5) startSubmitCooldown(5 - secondsSince);
  }
}
// Put an old submission back in the editor. The current text is only lost if it is not already one of the submissions.
const confirmDialog = useConfirmDialog();
async function loadFromHistory(sub) {
  const here = code.value.trim();
  if (here && !isPristine(code.value) && !submissions.value.some((x) => (x.code || '').trim() === here)
      && !await confirmDialog.ask('Replace the code in the editor? It has not been submitted.', { confirmLabel: 'Replace', danger: false })) return;
  code.value = sub.code || '';
  if (sub.language === 'c' || sub.language === 'cpp') solveLang.value = sub.language;
}
async function loadSubs() {
  submissions.value = await api.get(`/api/practice/${props.slug}/submissions`);
  problem.value.solved = submissions.value.some((s) => s.verdict === 'Accepted' && s.score >= 1);
  // Self-heal if a practiceResult push was ever missed (e.g. a dropped connection) —
  // otherwise "Still checking…" could get stuck showing after grading actually finished.
  if (submittingId.value) {
    const match = submissions.value.find((s) => s.id === submittingId.value);
    if (match && match.status === 'Done') { submittingId.value = null; testProgress.value = null; }
  }
  // Celebrate a genuine first-time solve as soon as we see it — whether that's via a live
  // push or discovered here on reload/reopen after grading finished while unwatched (e.g.
  // the tab was closed mid-grading). xpAwarded is only >0 the one time a problem is newly
  // solved; the localStorage marker stops a later revisit from re-celebrating it on this
  // device — but the marker doesn't exist yet on a device that's never opened this problem,
  // so we also require the grading to be recent: otherwise opening an already-solved problem
  // from a second device would replay the celebration for a solve that happened long ago.
  const latest = submissions.value[0];
  const judgedRecently = latest?.judgedAt && (Date.now() - new Date(latest.judgedAt + (latest.judgedAt.endsWith('Z') ? '' : 'Z')).getTime()) < 60_000;
  if (latest?.status === 'Done' && latest.verdict === 'Accepted') {
    markDraftAccepted(auth.user?.id, draftScope.value);
    if (latest.xpAwarded > 0 && judgedRecently && !alreadyCelebrated(auth.user?.id, draftScope.value, latest.id)) {
      await progress.refresh();
      celebrate({ level: problem.value?.level, bonus: progress.solvedToday > 1 ? 1 : 0 });
      celebrationToast.show({
        xpGained: latest.xpAwarded, level: progress.level, xp: progress.xp, solvedToday: progress.solvedToday,
      });
      markCelebrated(auth.user?.id, draftScope.value, latest.id);
    }
  }
}

async function run() {
  if (runCooldown.value > 0) return;
  error.value = ''; running.value = true; runOut.value = null;
  try {
    runOut.value = await api.post('/api/run', { language: solveLang.value, code: code.value, stdin: stdin.value, bankProblemId: pid.value });
    startRunCooldown(2);
  } catch (e) { error.value = e.message; }
  finally { running.value = false; }
}

async function submit() {
  if (submitCooldown.value > 0) return;
  error.value = ''; submitting.value = true; testProgress.value = null;
  try {
    const res = await api.post(`/api/practice/${props.slug}/submit`, { code: code.value, language: solveLang.value, localDay: localDayKey() });
    submittingId.value = res.submissionId;
    queuedAhead.value = res.queuedAhead ?? null;
    startSubmitCooldown(5);
    await loadSubs();
  } catch (e) { error.value = e.message; }
  finally { submitting.value = false; }
}

watch(code, () => {
  clearTimeout(saveTimer);
  saveTimer = setTimeout(saveDraftNow, 500);
});
watch(solveLang, saveDraftNow);
// The verdict normally arrives over SignalR, but a blocked or dropped connection (a campus proxy, a phone that
// went to sleep) would leave "still checking…" up for good even though grading finished in a fraction of a
// second. While a submission is pending, also ask the server now and then; loadSubs() closes it once it is Done.
let pendingPoll = null;
watch(submittingId, (id) => {
  clearInterval(pendingPoll);
  if (!id) return;
  let tries = 0;
  pendingPoll = setInterval(() => {
    if (++tries > 120) { clearInterval(pendingPoll); return; }   // ~4 minutes, then leave it to a refresh
    loadSubs().catch(() => { /* try again on the next tick */ });
  }, 2000);
});


onMounted(async () => {
  try { await load(); } catch (e) { error.value = e.message; return; }
  window.addEventListener('beforeunload', saveDraftNow);
  progress.refresh();
  conn = createBoardConnection();
  conn.on('practiceResult', (dto) => {
    if (dto.bankProblemId === pid.value) loadSubs();
    if (dto.id === submittingId.value) { testProgress.value = null; submittingId.value = null; }
  });
  conn.on('submissionProgress', (p) => {
    if (p.kind === 'practice' && p.submissionId === submittingId.value) testProgress.value = { current: p.current, total: p.total };
  });
  conn.on('progressBumped', (p) => { progress.$patch({ ...p, ready: true }); });
  try { await conn.start(); } catch { /* realtime best-effort */ }
});
onBeforeUnmount(async () => {
  clearInterval(pendingPoll);
  clearTimeout(saveTimer);
  clearInterval(submitCooldownTimer);
  clearInterval(runCooldownTimer);
  saveDraftNow();
  window.removeEventListener('beforeunload', saveDraftNow);
  try { await conn?.stop(); } catch {}
});
</script>

<template>
  <div v-if="problem" class="h-full">
   <SplitPane direction="horizontal" :storage-key="guiding ? 'beecoding.split.solve-first' : 'beecoding.split.solve-main'" :initial="42" :initial-stacked="guiding ? 62 : 34" :min="260">
    <template #a>
    <div class="h-full overflow-y-auto p-5 border-r border-slate-200 dark:border-slate-800">
      <RouterLink to="/practice" class="text-sm text-slate-500 dark:text-slate-400">← {{ tr('back to Practice') }}</RouterLink>
      <div class="flex items-center gap-2 mt-2 mb-1 flex-wrap">
        <h1 class="text-lg font-bold">{{ problem.title }}</h1>
        <LevelBadge :level="problem.level" />
        <span v-if="problem.authorName" class="text-xs text-slate-500 dark:text-slate-400">{{ tr('by {name}', { name: problem.authorName }) }}</span>
        <span v-if="problem.solved" class="text-[11px] px-1.5 py-0.5 rounded bg-emerald-100 text-emerald-700 dark:bg-emerald-500/15 dark:text-emerald-300">{{ tr('✓ solved') }}</span>
        <span v-for="t in (problem.tags ? problem.tags.split(',') : [])" :key="t"
              class="text-[11px] px-1.5 py-0.5 rounded bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-400">{{ t }}</span>
        <span v-if="problem.isPublic" class="ml-auto flex items-center gap-2">
          <button type="button" class="row-action-btn" @click="copyLink"><Icon name="copy" /> {{ linkCopied ? tr('Copied ✓') : tr('Copy link') }}</button>
          <ProblemFeedback kind="practice" :slug="props.slug" />
        </span>
      </div>
      <div class="text-xs text-slate-500 dark:text-slate-400 mb-3">
        {{ langNote || (solveLang === 'c' ? 'C' : 'C++') }} · {{ tr('limit {ms} ms · {kb} KB', { ms: problem.timeLimitMs, kb: problem.memoryLimitKb }) }}
        <span v-if="progress.streak > 0">· <Icon name="flame" /> {{ tr('{n}-day streak', { n: progress.streak }) }}</span>
      </div>
      <p v-if="problem.bannedHeaders || problem.bannedSymbols" class="mb-3 text-xs bg-rose-50 dark:bg-rose-500/10 text-rose-700 dark:text-rose-300 rounded-lg px-3 py-2 space-y-0.5">
        <span v-if="problem.bannedHeaders" class="block"><Icon name="ban" /> {{ tr('Banned headers:') }} <span class="font-mono">{{ problem.bannedHeaders }}</span> (and <span class="font-mono">{{ tr('bits/stdc++.h') }}</span>).</span>
        <span v-if="problem.bannedSymbols" class="block"><Icon name="ban" /> {{ tr('Banned functions:') }} <span class="font-mono">{{ problem.bannedSymbols }}</span>.</span>
        <span class="block">{{ tr('Implement it yourself — a violation fails as a Compile Error, on Run and Submit.') }}</span>
      </p>
      <p v-if="problem.inputFileName" class="mb-3 text-xs bg-sky-50 dark:bg-sky-500/10 text-sky-700 dark:text-sky-300 rounded-lg px-3 py-2">
        <Icon name="file" /> {{ tr('This problem reads input from a file named') }} <span class="font-mono">{{ problem.inputFileName }}</span> {{ tr('in the current directory — not from stdin.') }}
      </p>

      <FirstProblemGuide v-if="guiding" :language="solveLang" :code="code" :run-out="runOut" :submissions="submissions" @close="guideClosed = true" />

      <NextProblems :slug="props.slug" :solved="!!problem.solved" />
      <EasierProblems :slug="props.slug" :solved="!!problem.solved" :attempts="submissions.length" />

      <div v-if="restored" class="mb-3 text-xs bg-amber-100 dark:bg-amber-500/15 text-amber-800 dark:text-amber-200 rounded-lg px-3 py-2 flex items-center gap-2 flex-wrap">
        <span>{{ tr('↩︎ Restored your unsaved code from {when}.', { when: restoredAt }) }}</span>
        <button @click="useTemplate" class="underline hover:no-underline">{{ tr('Use the template instead') }}</button>
        <button @click="restored = false" class="ml-auto text-amber-600 dark:text-amber-300" :title="tr('Dismiss')" :aria-label="tr('Dismiss')">✕</button>
      </div>


      <p class="text-[11px] text-amber-700 dark:text-amber-400 mb-2">
        <Icon name="lock" /> {{ tr('Protected problem — served as an image watermarked with your identity.') }}
      </p>
      <div :data-tour="aiChecked ? 'statement' : null">
      <ContentGuard :active="true" :watermark="''">
        <StatementImage :bank-slug="props.slug" />
      </ContentGuard>
      </div>

      <div v-if="problem.sampleTests?.length" class="mt-3 flex items-center gap-2 flex-wrap">
        <span class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Load sample input:') }}</span>
        <button v-for="(t, i) in problem.sampleTests" :key="i" @click="stdin = t.stdin"
                class="text-xs px-2 py-0.5 rounded border border-slate-300 dark:border-slate-700 hover:border-amber-400">
          {{ tr('Sample {n}', { n: i + 1 }) }}
        </button>
      </div>

      <AiHint @checked="aiChecked = true" :bank-problem-id="pid" :language="solveLang" :code="code" :stdin="stdin"
              :verdict="submissions[0]?.status === 'Done' ? submissions[0]?.verdict : ''"
              :compiler-output="runOut && !runOut.compileOk ? runOut.compilerOutput : (submissions[0]?.compilerOutput || '')"
              :stderr="runOut?.stderr || ''" />

      <h3 data-tour="history" class="font-semibold text-sm mt-5 mb-2">{{ tr('History') }}</h3>
      <SubmissionHistory :submissions="submissions" :current-code="code" @load="loadFromHistory" />
    </div>
    </template>

    <template #b>
    <SplitPane direction="vertical" foldable storage-key="beecoding.split.solve-console" :initial="66" :min="110">
      <template #a>
        <MonacoEditor data-tour="editor" v-model="code" :language="solveLang" :lsp="solveLang" :filename="props.slug" />
      </template>
      <template #b>
      <div data-tour="io" class="h-full overflow-y-auto border-t border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-3 space-y-2">
        <div class="flex gap-2 items-center">
          <button @click="run" :disabled="running || runCooldown > 0"
                  class="bg-slate-800 dark:bg-slate-700 text-white rounded-lg px-4 py-1.5 text-sm font-medium disabled:opacity-50">
            {{ running ? tr('Running…') : runCooldown > 0 ? tr('Wait {n}s', { n: runCooldown }) : tr('Run') }}
          </button>
          <button data-tour="submit" @click="submit" :disabled="submitting || submitCooldown > 0"
                  class="bg-amber-500 text-slate-900 rounded-lg px-4 py-1.5 text-sm font-medium disabled:opacity-50">
            {{ submitting ? tr('Submitting…') : submitCooldown > 0 ? tr('Wait {n}s', { n: submitCooldown }) : tr('Submit') }}
          </button>
          <span v-if="langs.length > 1" class="ml-auto inline-flex rounded-lg border border-slate-300 dark:border-slate-700 overflow-hidden text-xs">
            <button v-for="l in langs" :key="l" @click="setLang(l)"
                    class="px-2.5 py-1"
                    :class="solveLang === l ? 'bg-slate-800 text-white dark:bg-slate-600' : 'text-slate-500 dark:text-slate-400'">
              {{ l === 'c' ? 'C' : 'C++' }}
            </button>
          </span>
        </div>
        <div v-if="testProgress" class="flex items-center gap-2 text-xs text-slate-500 dark:text-slate-400">
          <span class="flex-1 h-1.5 rounded-full bg-slate-200 dark:bg-slate-700 overflow-hidden">
            <span class="block h-full bg-amber-400 transition-all duration-300 ease-out"
                  :style="{ width: (testProgress.current / testProgress.total * 100) + '%' }"></span>
          </span>
          <span class="tabular-nums">{{ tr('Testcase {a}/{b}', { a: testProgress.current, b: testProgress.total }) }}</span>
        </div>
        <div v-else-if="submittingId" class="text-xs text-slate-500 dark:text-slate-400 animate-pulse">
          <template v-if="queuedAhead > 0">{{ tr(queuedAhead === 1 ? '⏳ The judge is busy — {n} submission ahead of yours. It will start on its own.' : '⏳ The judge is busy — {n} submissions ahead of yours. It will start on its own.', { n: queuedAhead }) }}</template>
          <template v-else>{{ tr('Still checking your last submission…') }}</template>
        </div>
        <div class="grid grid-cols-2 gap-2">
          <div>
            <label class="text-xs text-slate-500 dark:text-slate-400">{{ problem.inputFileName ? tr('input — written to the file {file}', { file: problem.inputFileName }) : tr('stdin') }}</label>
            <textarea :aria-label="tr('Input (stdin)')" v-model="stdin" :style="{ fontSize: editorFontSize + 'px' }"
                      class="w-full h-20 resize-y border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-2 py-1 font-mono"></textarea>
          </div>
          <div>
            <RunOutput :result="runOut" :font-size="editorFontSize" :running="running" @run="run" />
          </div>
        </div>
        <p v-if="error" role="alert" class="text-sm text-red-600 dark:text-red-400">{{ tr(error) }}</p>
      </div>
      </template>
    </SplitPane>
    </template>
   </SplitPane>
   <ReducedMotionNotice />
  </div>
</template>
