<script setup>
import { useConfirmDialog } from '../stores/confirmDialog';
import { agoShort as ago } from '../lib/timeAgo';
import { tr } from '../lib/i18n';
import Chevron from '../components/Chevron.vue';
import RunOutput from '../components/RunOutput.vue';
import Icon from '../components/Icon.vue';
import { ref, onMounted, onBeforeUnmount, computed, watch } from 'vue';
import { api } from '../lib/api';
import { useAuth } from '../stores/auth';
import { useProgress } from '../stores/progress';
import { useCelebrationToast } from '../stores/celebrationToast';
import { createBoardConnection } from '../lib/signalr';
import MonacoEditor from '../components/MonacoEditor.vue';
import VerdictBadge from '../components/VerdictBadge.vue';
import LevelBadge from '../components/LevelBadge.vue';
import ProblemFeedback from '../components/ProblemFeedback.vue';
import ContentGuard from '../components/ContentGuard.vue';
import StatementImage from '../components/StatementImage.vue';
import ExamCountdown from '../components/ExamCountdown.vue';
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

const props = defineProps({ slug: { type: String, required: true }, problemSlug: { type: String, required: true } });
const auth = useAuth();
const progress = useProgress();
const celebrationToast = useCelebrationToast();

const board = ref(null);
const problem = ref(null);
// internal id of the loaded problem — used for API calls / SignalR that key by int id
const pid = computed(() => problem.value?.id);
// Students get `sampleTests`; staff get the owner DTO (`testCases`), whose sample rows are the same thing.
const samples = computed(() => problem.value?.sampleTests ?? (problem.value?.testCases || []).filter(t => t.isSample));
// The statement is always the protected, watermarked image on this page — students and teachers alike, no per-board opt-out.
// Staff read and change the text on the edit page (the "Edit problem" link in the header), the only place it is shown as text.
const watermark = computed(() =>
  `${auth.user?.email || auth.user?.displayName || ''} · ${new Date().toLocaleString()}`);
const code = ref('');
const stdin = ref('');
const solveLang = ref('cpp');   // 'c' | 'cpp' — student's choice of compiler

// local autosave so an accidental refresh doesn't wipe the editor
const draftScope = computed(() => `board:${props.problemSlug}`);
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

// languages this problem accepts (empty allow-list on the problem => all of them)
const langs = computed(() => allowedLangs(problem.value?.allowedLanguages));
const langNote = computed(() =>
  problem.value?.allowedLanguages ? langLabel(problem.value.allowedLanguages) : '');

function setLang(l) {
  if (l === solveLang.value || !langs.value.includes(l)) return;
  solveLang.value = l;
  // swap the boilerplate only if the student hasn't written their own code
  if (isPristine(code.value)) code.value = CODE_TEMPLATES[l] || '';
  try { localStorage.setItem('beecoding.lang', l); } catch { /* ignore */ }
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
const myPost = ref({ postId: null, hiddenByStudent: false });
const aiChecked = ref(false);
const postReady = ref(false);   // the tour waits for this, so the hide-from-classmates button is on screen when it starts
let conn = null;

const mine = computed(() => submissions.value.filter((s) => s.mine));
const latestMine = computed(() => mine.value[0]);
// Read out by screen readers (the verdict arrives asynchronously over SignalR).
const verdictAnnouncement = computed(() => !latestMine.value ? '' : latestMine.value.status === 'Done' ? `Verdict: ${latestMine.value.verdict}` : tr('Judging your submission'));

// lecturing mode
const isStaff = computed(() => board.value?.role === 'Owner' || board.value?.role === 'Teacher');
const lecture = ref(null);            // { code, language, teacherName, updatedAt } — what the teacher is typing (seen by students)
const showLecture = ref(true);
const studentDrafts = ref({});        // userId -> { authorName, code, updatedAt } — for the teacher monitor
const openStudent = ref(null);
const showMonitor = ref(true);
const studentList = computed(() =>
  Object.entries(studentDrafts.value)
    .map(([uid, d]) => ({ uid, ...d }))
    .sort((a, b) => (b.updatedAt || '').localeCompare(a.updatedAt || '')));

let lectureTimer = null;
function pushLectureSoon() {
  if (!conn || conn.state !== 'Connected' || !isStaff.value || !board.value?.lecturingMode) return;
  clearTimeout(lectureTimer);
  lectureTimer = setTimeout(() => {
    conn.invoke('PushLecture', board.value.id, pid.value, code.value, solveLang.value, '', false).catch(() => {});
  }, 700);
}
function pushLectureNow() {
  if (conn?.state === 'Connected' && isStaff.value && board.value?.lecturingMode)
    conn.invoke('PushLecture', board.value.id, pid.value, code.value, solveLang.value, '', false).catch(() => {});
}
function useLectureCode() {
  if (!lecture.value) return;
  code.value = lecture.value.code;
  if (lecture.value.language === 'c' || lecture.value.language === 'cpp') setLang(lecture.value.language);
}

async function load() {
  board.value = await api.get(`/api/boards/${props.slug}`);
  problem.value = await api.get(`/api/boards/${props.slug}/problems/${props.problemSlug}`);
  let pref = null;
  try { pref = localStorage.getItem('beecoding.lang'); } catch { /* ignore */ }
  const allowed = allowedLangs(problem.value.allowedLanguages);
  solveLang.value = allowed.includes(pref) ? pref : allowed[0];
  code.value = CODE_TEMPLATES[solveLang.value] || '';

  // bring back an unsaved draft from a previous visit / refresh
  const d = loadDraft(auth.user?.id, draftScope.value);
  if (d && d.code.trim() && !isPristine(d.code)) {
    code.value = d.code;
    if (d.lang === 'c' || d.lang === 'cpp') solveLang.value = d.lang;
    restored.value = true;
    restoredAt.value = new Date(d.ts).toLocaleString();
  }

  if (samples.value[0]) stdin.value = samples.value[0].stdin;
  await loadSubs();
  // Resume tracking a still-grading submission across a refresh/reopen — otherwise the
  // progress bar only ever shows up for the exact submit() call that started it.
  const myLatest = submissions.value.find((s) => s.mine);
  if (myLatest && myLatest.status !== 'Done') submittingId.value = myLatest.id;
  // Same for the submit cooldown — the server enforces it regardless, but without this the
  // button would look enabled for a few seconds after a reload right after submitting.
  if (myLatest) {
    const secondsSince = (Date.now() - new Date(myLatest.createdAt + (myLatest.createdAt.endsWith('Z') ? '' : 'Z')).getTime()) / 1000;
    if (secondsSince < 5) startSubmitCooldown(5 - secondsSince);
  }
}
// Put an old submission of mine back in the editor. The current text is only lost if it is not already one of my submissions.
const confirmDialog = useConfirmDialog();
async function loadFromHistory(sub) {
  const here = code.value.trim();
  if (here && !isPristine(code.value) && !submissions.value.some((x) => x.mine && (x.code || '').trim() === here)
      && !await confirmDialog.ask('Replace the code in the editor? It has not been submitted.', { confirmLabel: 'Replace', danger: false })) return;
  code.value = sub.code || '';
  if (sub.language === 'c' || sub.language === 'cpp') solveLang.value = sub.language;
}
async function loadSubs() {
  submissions.value = await api.get(`/api/problems/${pid.value}/submissions`);
  // Self-heal if a submissionResult push was ever missed (e.g. a dropped connection) —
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
  const mineLatest = submissions.value.find((s) => s.mine);
  const judgedRecently = mineLatest?.judgedAt && (Date.now() - new Date(mineLatest.judgedAt + (mineLatest.judgedAt.endsWith('Z') ? '' : 'Z')).getTime()) < 60_000;
  if (mineLatest?.status === 'Done' && mineLatest.verdict === 'Accepted') {
    markDraftAccepted(auth.user?.id, draftScope.value);
    if (mineLatest.xpAwarded > 0 && judgedRecently && !alreadyCelebrated(auth.user?.id, draftScope.value, mineLatest.id)) {
      await progress.refresh();
      celebrate({ level: problem.value?.level, bonus: progress.solvedToday > 1 ? 1 : 0 });
      celebrationToast.show({
        xpGained: mineLatest.xpAwarded, level: progress.level, xp: progress.xp, solvedToday: progress.solvedToday,
      });
      markCelebrated(auth.user?.id, draftScope.value, mineLatest.id);
    }
  }
}

async function run() {
  if (runCooldown.value > 0) return;
  error.value = ''; running.value = true; runOut.value = null;
  try {
    runOut.value = await api.post('/api/run', { language: solveLang.value, code: code.value, stdin: stdin.value, problemId: pid.value });
    startRunCooldown(2);
  } catch (e) { error.value = e.message; }
  finally { running.value = false; }
}

async function submit() {
  if (submitCooldown.value > 0) return;
  error.value = ''; submitting.value = true; testProgress.value = null;
  try {
    const res = await api.post(`/api/problems/${pid.value}/submit`, { code: code.value, language: solveLang.value, localDay: localDayKey() });
    submittingId.value = res.submissionId;
    queuedAhead.value = res.queuedAhead ?? null;
    startSubmitCooldown(5);
    await loadSubs();
  } catch (e) { error.value = e.message; }
  finally { submitting.value = false; }
}

async function toggleHiddenFromPeers() {
  const next = !myPost.value.hiddenByStudent;
  await api.patch(`/api/posts/${myPost.value.postId}/visibility`, { hiddenByStudent: next });
  myPost.value.hiddenByStudent = next;
  await loadSubs();
}

let draftTimer = null;
const isStudent = () => auth.user?.role === 'Student';

function pushDraftSoon() {
  if (!conn || conn.state !== 'Connected' || !isStudent()) return;
  clearTimeout(draftTimer);
  draftTimer = setTimeout(() => {
    conn.invoke('PushDraft', board.value.id, pid.value, code.value).catch(() => {});
  }, 900);
}
watch(code, () => {
  pushDraftSoon();
  pushLectureSoon();
  clearTimeout(saveTimer);
  saveTimer = setTimeout(saveDraftNow, 500);
});
watch(solveLang, () => { saveDraftNow(); pushLectureSoon(); });
watch(() => board.value?.lecturingMode, (on) => { if (on) pushLectureNow(); });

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
  // Make sure a wall card exists for this student even before they run/submit.
  if (isStudent()) {
    try { myPost.value = await api.post(`/api/problems/${pid.value}/post`); } catch { /* ignore */ }
  }
  postReady.value = true;

  conn = createBoardConnection();
  conn.on('submissionResult', (dto) => {
    if (dto.problemId === pid.value) { loadSubs(); progress.refresh(); }
    if (dto.id === submittingId.value) { testProgress.value = null; submittingId.value = null; }
  });
  conn.on('submissionProgress', (p) => {
    if (p.kind === 'board' && p.submissionId === submittingId.value) testProgress.value = { current: p.current, total: p.total };
  });
  conn.on('progressBumped', (p) => { progress.$patch({ ...p, ready: true }); });
  conn.on('examModeChanged', async () => {   // the exam switches may have changed under an open editor
    try {
      const p = await api.get(`/api/boards/${props.slug}/problems/${props.problemSlug}`);
      problem.value = { ...problem.value, examMode: p.examMode, blockPaste: p.blockPaste, noAiHints: p.noAiHints };
    } catch { /* ignore */ }
  });
  conn.on('boardSettingsChanged', async () => {
    try { board.value = await api.get(`/api/boards/${props.slug}`); } catch { /* ignore */ }
  });
  conn.on('lectureUpdated', (l) => {
    if (l.problemId === pid.value && !isStaff.value) lecture.value = l;
  });
  conn.on('draftUpdated', (d) => {
    if (d.problemId === pid.value && isStaff.value && d.userId !== auth.user?.id)
      studentDrafts.value[d.userId] = { authorName: d.authorName, code: d.code, updatedAt: d.updatedAt };
  });
  try {
    await conn.start();
    await conn.invoke('JoinBoard', board.value.id);
    if (isStudent()) conn.invoke('PushDraft', board.value.id, pid.value, code.value).catch(() => {});
    if (isStaff.value) {
      pushLectureNow();
      try {
        const ds = await conn.invoke('GetDrafts', board.value.id);
        (ds || []).filter((d) => d.problemId === pid.value && d.userId !== auth.user?.id)
          .forEach((d) => { studentDrafts.value[d.userId] = { authorName: d.authorName, code: d.code, updatedAt: d.updatedAt }; });
      } catch { /* ignore */ }
    } else {
      try {
        const l = await conn.invoke('GetLecture', board.value.id, pid.value);
        if (l) lecture.value = l;
      } catch { /* ignore */ }
    }
  } catch {}
});
onBeforeUnmount(async () => {
  clearInterval(pendingPoll);
  clearTimeout(draftTimer);
  clearTimeout(saveTimer);
  clearTimeout(lectureTimer);
  clearInterval(submitCooldownTimer);
  clearInterval(runCooldownTimer);
  saveDraftNow();
  window.removeEventListener('beforeunload', saveDraftNow);
  try { await conn?.stop(); } catch {}
});

</script>

<template>
  <div v-if="problem" class="h-full">
   <SplitPane direction="horizontal" storage-key="beecoding.split.solve-main" :initial="42" :initial-stacked="34" :min="260">
    <template #a>
    <!-- Left: statement + submissions -->
    <div class="h-full overflow-y-auto p-5 border-r border-slate-200 dark:border-slate-800">
      <p class="sr-only" role="status">{{ verdictAnnouncement }}</p>
      <RouterLink :to="`/boards/${props.slug}`" class="text-sm text-slate-500 dark:text-slate-400">← {{ tr('back to board') }}</RouterLink>
      <div class="flex items-center gap-2 mt-2 mb-1 flex-wrap">
        <h1 class="text-lg font-bold">{{ problem.title }}</h1>
        <RouterLink v-if="isStaff" :to="`/boards/${props.slug}/problems/${props.problemSlug}/edit`" class="row-action-btn row-action-btn--accent">{{ tr('Edit problem') }}</RouterLink>
        <LevelBadge :level="problem.level" />
        <span v-for="t in (problem.tags ? problem.tags.split(',') : [])" :key="t"
              class="text-[11px] px-1.5 py-0.5 rounded bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-400">{{ t }}</span>
        <span class="ml-auto"><ProblemFeedback kind="board" :board-slug="props.slug" :slug="props.problemSlug" /></span>
      </div>
      <div class="text-xs text-slate-500 dark:text-slate-400 mb-3">
        {{ langNote || (solveLang === 'c' ? 'C' : 'C++') }} · {{ tr('limit {ms} ms · {kb} KB', { ms: problem.timeLimitMs, kb: problem.memoryLimitKb }) }}
        <span v-if="progress.streak > 0">· <Icon name="flame" /> {{ tr('{n}-day practice streak', { n: progress.streak }) }}</span>
      </div>
      <p v-if="problem.bannedHeaders || problem.bannedSymbols" class="mb-3 text-xs bg-rose-50 dark:bg-rose-500/10 text-rose-700 dark:text-rose-300 rounded-lg px-3 py-2 space-y-0.5">
        <span v-if="problem.bannedHeaders" class="block"><Icon name="ban" /> {{ tr('Banned headers:') }} <span class="font-mono">{{ problem.bannedHeaders }}</span> (and <span class="font-mono">{{ tr('bits/stdc++.h') }}</span>).</span>
        <span v-if="problem.bannedSymbols" class="block"><Icon name="ban" /> {{ tr('Banned functions:') }} <span class="font-mono">{{ problem.bannedSymbols }}</span>.</span>
        <span class="block">{{ tr('Implement it yourself — a violation fails as a Compile Error, on Run and Submit.') }}</span>
      </p>
      <ExamCountdown v-if="problem.closesAt && !problem.closed && !isStaff" :closes-at="problem.closesAt" :server-now="problem.serverNow"
                     @closed="problem = { ...problem, closed: true }" />
      <p v-if="problem.closed && !isStaff" class="mb-3 text-xs bg-rose-50 dark:bg-rose-500/10 text-rose-700 dark:text-rose-300 rounded-lg px-3 py-2">
        <Icon name="lock" /> {{ tr('This session is closed — you can still read and run code, but new submissions are no longer accepted.') }}
      </p>
      <p v-if="problem.inputFileName" class="mb-3 text-xs bg-sky-50 dark:bg-sky-500/10 text-sky-700 dark:text-sky-300 rounded-lg px-3 py-2">
        <Icon name="file" /> {{ tr('This problem reads input from a file named') }} <span class="font-mono">{{ problem.inputFileName }}</span> {{ tr('in the current directory — not from stdin.') }}
      </p>

      <div v-if="restored" class="mb-3 text-xs bg-amber-100 dark:bg-amber-500/15 text-amber-800 dark:text-amber-200 rounded-lg px-3 py-2 flex items-center gap-2 flex-wrap">
        <span>{{ tr('↩︎ Restored your unsaved code from {when}.', { when: restoredAt }) }}</span>
        <button @click="useTemplate" class="underline hover:no-underline">{{ tr('Use the template instead') }}</button>
        <button @click="restored = false" class="ml-auto text-amber-600 dark:text-amber-300" :title="tr('Dismiss')" :aria-label="tr('Dismiss')">✕</button>
      </div>

      <p class="text-[11px] text-amber-700 dark:text-amber-400 mb-2">
        <Icon name="lock" /> {{ tr('Protected problem — served as an image watermarked with your identity.') }}
      </p>

      <div :data-tour="postReady && (aiChecked || (!isStaff && problem?.noAiHints)) ? 'statement' : null">
      <ContentGuard :active="true" :watermark="''">
        <StatementImage :problem-slug="props.problemSlug" />
      </ContentGuard>
      </div>

      <div v-if="samples.length" class="mt-3 flex items-center gap-2 flex-wrap">
        <span class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Load sample input:') }}</span>
        <button v-for="(t, i) in samples" :key="i" @click="stdin = t.stdin"
                class="text-xs px-2 py-0.5 rounded border border-slate-300 dark:border-slate-700 hover:border-amber-400">
          {{ tr('Sample {n}', { n: i + 1 }) }}
        </button>
      </div>

      <button v-if="isStudent() && myPost.postId" data-tour="peers" @click="toggleHiddenFromPeers"
              class="mt-4 w-full text-sm px-3 py-2 rounded-lg border flex items-center justify-center gap-2"
              :class="myPost.hiddenByStudent
                ? 'bg-purple-100 text-purple-700 border-purple-200 dark:bg-purple-500/15 dark:text-purple-300 dark:border-purple-500/30'
                : 'text-slate-500 dark:text-slate-400 border-slate-200 dark:border-slate-700 hover:border-slate-400'">
        <Icon :name="myPost.hiddenByStudent ? 'lock' : 'users'" /> {{ myPost.hiddenByStudent ? tr('Live code & progress hidden from classmates') : tr('Hide live code & progress from classmates') }}
      </button>

      <!-- lecturing mode: teacher's live code, shown to students -->
      <div v-if="board?.lecturingMode && !isStaff && lecture" class="mt-4 border border-sky-200 dark:border-sky-500/30 rounded-xl overflow-hidden">
        <button @click="showLecture = !showLecture"
                class="w-full flex items-center justify-between px-3 py-2 text-sm font-semibold bg-sky-50 dark:bg-sky-500/10 text-sky-700 dark:text-sky-300">
          <span><Icon name="present" /> {{ tr("{name}'s code · live", { name: lecture.teacherName }) }}</span>
          <span class="text-xs font-normal inline-flex items-center gap-1">{{ ago(lecture.updatedAt) }} <Chevron :open="showLecture" /></span>
        </button>
        <div v-if="showLecture" class="p-2 space-y-2">
          <pre class="bg-slate-900 text-slate-100 dark:bg-black rounded-lg p-2 font-mono text-xs overflow-auto max-h-72 whitespace-pre">{{ lecture.code || tr('(empty)') }}</pre>
          <button @click="useLectureCode" class="text-xs bg-sky-600 hover:bg-sky-700 text-white rounded-lg px-3 py-1">{{ tr('Copy into my editor') }}</button>
        </div>
      </div>

      <!-- lecturing mode: teacher watches students' live code -->
      <div v-if="isStaff && board?.lecturingMode" class="mt-4 border border-slate-200 dark:border-slate-800 rounded-xl overflow-hidden">
        <button @click="showMonitor = !showMonitor"
                class="w-full flex items-center justify-between px-3 py-2 text-sm font-semibold bg-slate-50 dark:bg-slate-800/60">
          <span><Icon name="eye" /> {{ tr('Student code · {n} live', { n: studentList.length }) }}</span>
          <Chevron :open="showMonitor" />
        </button>
        <div v-if="showMonitor" class="divide-y divide-slate-100 dark:divide-slate-800">
          <div v-for="s in studentList" :key="s.uid">
            <button @click="openStudent = openStudent === s.uid ? null : s.uid"
                    class="w-full flex items-center gap-2 px-3 py-1.5 text-sm text-left hover:bg-slate-50 dark:hover:bg-slate-800/40">
              <span class="flex-1 truncate">{{ s.authorName }}</span>
              <span class="text-[11px] text-slate-500 dark:text-slate-400">{{ ago(s.updatedAt) }}</span>
              <span class="text-slate-500 dark:text-slate-400"><Chevron :open="openStudent === s.uid" size="1rem" /></span>
            </button>
            <pre v-if="openStudent === s.uid"
                 class="bg-slate-900 text-slate-100 dark:bg-black rounded-lg m-2 p-2 font-mono text-xs overflow-auto max-h-72 whitespace-pre">{{ s.code || tr('(empty)') }}</pre>
          </div>
          <p v-if="!studentList.length" class="px-3 py-2 text-sm text-slate-500 dark:text-slate-400">{{ tr('No student is typing yet.') }}</p>
        </div>
      </div>

      <p v-if="!isStaff && problem?.noAiHints" class="mt-4 text-sm text-slate-500 dark:text-slate-400"><Icon name="lock" /> {{ tr('AI hints are switched off for this problem.') }}</p>
      <AiHint v-else @checked="aiChecked = true" :problem-id="pid" :language="solveLang" :code="code" :stdin="stdin"
              :verdict="latestMine?.status === 'Done' ? latestMine?.verdict : ''"
              :compiler-output="runOut && !runOut.compileOk ? runOut.compilerOutput : (latestMine?.compilerOutput || '')"
              :stderr="runOut?.stderr || ''" />

      <h3 data-tour="history" class="font-semibold text-sm mt-5 mb-2">{{ tr('Submissions') }}</h3>
      <SubmissionHistory :submissions="submissions" :current-code="code" show-author empty-text="No submissions yet. Run your code to test it, then Submit." @load="loadFromHistory" />
    </div>
    </template>

    <template #b>
    <!-- Right: editor + console -->
    <SplitPane direction="vertical" foldable storage-key="beecoding.split.solve-console" :initial="66" :min="110">
      <template #a>
        <MonacoEditor data-tour="editor" v-model="code" :language="solveLang" :lsp="solveLang" :filename="props.problemSlug"
                      :block-paste="!isStaff && !!problem?.blockPaste" />
      </template>
      <template #b>
      <div data-tour="io" class="h-full overflow-y-auto border-t border-slate-200 dark:border-slate-800 bg-white dark:bg-slate-900 p-3 space-y-2">
        <div class="flex gap-2 items-center">
          <button @click="run" :disabled="running || runCooldown > 0"
                  class="border border-slate-400 dark:border-slate-500 text-slate-800 dark:text-slate-100 hover:bg-slate-100 dark:hover:bg-slate-800 rounded-lg px-4 py-1.5 text-sm font-medium disabled:opacity-50">
            {{ running ? tr('Running…') : runCooldown > 0 ? tr('Wait {n}s', { n: runCooldown }) : tr('Run') }}
          </button>
          <button data-tour="submit" @click="submit" :disabled="submitting || submitCooldown > 0 || (problem.closed && !isStaff)"
                  class="bg-amber-500 hover:bg-amber-400 text-slate-900 rounded-lg px-4 py-1.5 text-sm font-semibold disabled:opacity-50">
            {{ submitting ? tr('Submitting…') : submitCooldown > 0 ? tr('Wait {n}s', { n: submitCooldown }) : tr('Submit') }}
          </button>
          <span v-if="langs.length > 1" class="ml-3 inline-flex rounded-lg border border-slate-300 dark:border-slate-700 overflow-hidden text-xs">
            <button v-for="l in langs" :key="l" @click="setLang(l)"
                    class="px-2.5 py-1"
                    :class="solveLang === l
                      ? 'bg-slate-800 text-white dark:bg-slate-600'
                      : 'text-slate-500 dark:text-slate-400'">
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
            <label for="stdin-input" class="text-xs text-slate-500 dark:text-slate-400">{{ problem.inputFileName ? tr('input — written to the file {file}', { file: problem.inputFileName }) : tr('stdin') }}</label>
            <textarea id="stdin-input" v-model="stdin" :style="{ fontSize: editorFontSize + 'px' }"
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
