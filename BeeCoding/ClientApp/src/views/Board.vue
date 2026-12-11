<script setup>
import { vModal } from '../lib/vModal';
import { tr } from '../lib/i18n';
import Icon from '../components/Icon.vue';
import { vClickOutside } from '../lib/clickOutside';
import { ref, reactive, onMounted, onBeforeUnmount, computed, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api } from '../lib/api';
import { withBase } from '../lib/base';
import { downloadFile } from '../lib/download';
import { useAuth } from '../stores/auth';
import { createBoardConnection } from '../lib/signalr';
import { useUndoToast } from '../stores/undoToast';
import ProgressGrid from '../components/ProgressGrid.vue';
import ExamOptions from '../components/ExamOptions.vue';
import { groupOptions, liveProblems, pickGroup, inSelection } from '../lib/boardGroups';
import PadletWall from '../components/PadletWall.vue';
import QrCode from '../components/QrCode.vue';
import BoardContinue from '../components/BoardContinue.vue';
import SubmissionView from '../components/SubmissionView.vue';
import { useConfirmDialog } from '../stores/confirmDialog';

const props = defineProps({ slug: { type: String, required: true } });
const auth = useAuth();
const route = useRoute();
const router = useRouter();
const undoToast = useUndoToast();
const confirmDialog = useConfirmDialog();

// Deep link from an LTI "review submission" launch (?viewSubmission=<id>, see LtiController)
// — open it once on load, then drop the query param so a refresh doesn't reopen it.
const ltiSubmissionId = ref(route.query.viewSubmission ? Number(route.query.viewSubmission) : null);
if (ltiSubmissionId.value) {
  const q = { ...route.query };
  delete q.viewSubmission;
  router.replace({ query: q });
}

const view = ref(localStorage.getItem('beecoding.boardView') || 'wall');
function setView(v) { view.value = v; localStorage.setItem('beecoding.boardView', v); }
function openCard({ problemSlug }) { router.push(`/boards/${props.slug}/problems/${problemSlug}`); }

const board = ref(null);
const problems = ref([]);
const groups = ref([]);
const progress = ref({ students: [], problems: [], cells: [], examMode: false, viewerIsStaff: false });
const presence = ref([]);
const error = ref('');
let conn = null;
let refreshTimer = null;

const isStaff = computed(() => board.value && board.value.role !== 'Student');
const hasGroups = computed(() => problems.value.some((p) => p.groupId != null));
const examProblems = computed(() => progress.value.problems.filter((p) => p.examMode));
const showQr = ref(false);
const joinUrl = computed(() =>
  board.value ? `${window.location.origin}${withBase('/join/' + board.value.joinCode)}` : '');

async function loadAll() {
  board.value = await api.get(`/api/boards/${props.slug}`);
  [problems.value, groups.value] = await Promise.all([
    api.get(`/api/boards/${props.slug}/problems`),
    api.get(`/api/boards/${props.slug}/groups`),
  ]);
  groupsLoaded.value = true;
  await loadProgress();
}
let progressAsked = 0;
async function loadProgress() {
  const asked = ++progressAsked;
  const answer = await api.get(`/api/boards/${props.slug}/progress?group=${selectedGroup.value}`);
  if (asked === progressAsked) progress.value = answer;   // a slower, older selection must not overwrite a newer one
}
// One choice for Wall and Grid, remembered per board on this device.
const GROUP_KEY = `beecoding.board.group.${props.slug}`;
const savedGroup = ref((() => { try { return localStorage.getItem(GROUP_KEY); } catch { return null; } })());
const options = computed(() => groupOptions(groups.value, liveProblems(groups.value, problems.value)));
const groupsLoaded = ref(false);   // the selection is known only then: Wall and Grid ask the server for that part alone
const selectedGroup = computed({
  get: () => (options.value.length ? pickGroup(savedGroup.value, options.value) : 'all'),
  set: (v) => { savedGroup.value = v; try { localStorage.setItem(GROUP_KEY, v); } catch { /* the choice just does not persist */ } },
});
const shows = computed(() => inSelection(selectedGroup.value, groups.value));
const shownProblems = computed(() => progress.value.problems.filter(shows.value));
// Arriving from a notification about a problem outside the selection: show its group (for this visit only).
watch([() => route.query.problem, () => progress.value.problems], ([pid]) => {
  const p = pid && progress.value.problems.find((x) => x.id === Number(pid));
  if (p && !shows.value(p)) savedGroup.value = p.groupId == null ? 'none' : String(p.groupId);
});
watch(selectedGroup, () => { if (groupsLoaded.value) loadProgress().catch((e) => { error.value = e.message; }); });
const wallSignal = ref(0);
const drafts = reactive({});   // "problemId:userId" -> { code, updatedAt, authorName }
function scheduleRefresh() {
  clearTimeout(refreshTimer);
  refreshTimer = setTimeout(loadProgress, 250);
  wallSignal.value++;
}

// The board's own exam switches (ungrouped problems).
async function saveExam(next) {
  try { board.value = await api.patch(`/api/boards/${props.slug}`, { examMode: next.examMode, blockPaste: next.blockPaste, noAiHints: next.noAiHints, allowedIps: next.allowedIps || '' }); }
  catch (e) { error.value = e.message; }
  await loadProgress();
}
const boardExamLabels = computed(() => [
  board.value?.examMode && 'peers hidden', board.value?.blockPaste && 'no paste', board.value?.noAiHints && 'no AI hints',
].filter(Boolean));
async function toggleLecturing() {
  board.value = await api.patch(`/api/boards/${props.slug}`, { lecturingMode: !board.value.lecturingMode });
}
async function toggleProposals() {
  board.value = await api.patch(`/api/boards/${props.slug}`, { allowProposals: !board.value.allowProposals });
}
// proposals from members waiting on the owner (badge on the Problems link)
const pendingProposals = ref(0);
async function loadPendingProposals() {
  if (!board.value?.isOwner) return;
  try { pendingProposals.value = (await api.get(`/api/boards/${props.slug}/proposals/count`)).pending; } catch { /* no badge */ }
}
async function removeStudent(student) {
  const ok = await confirmDialog.ask(
    `Remove ${student.displayName} from “${board.value.title}”?\nTheir submissions are kept. They can rejoin with the join code.`,
    { confirmLabel: tr('Remove student') });
  if (!ok) return;
  try {
    await api.del(`/api/boards/${props.slug}/members/${student.userId}`);
    await loadProgress();
    await refreshDrafts();
    wallSignal.value++;
  } catch (e) { error.value = e.message; }
}
async function makeTeacher(student) {
  const ok = await confirmDialog.ask(tr('Make {p0} a teacher of “{p1}”? They will see every student’s code and live drafts.', { p0: student.displayName, p1: board.value.title }),
    { confirmLabel: tr('Make teacher'), danger: false });
  if (!ok) return;
  try { await api.post(`/api/boards/${props.slug}/members/${student.userId}/make-teacher`); await loadProgress(); }
  catch (e) { error.value = e.message; }
}
// The board's other teachers, for the owner: remove one, or turn one back into a student.
const showTeachers = ref(false);
const teachers = ref([]);
async function loadTeachers() {
  try { teachers.value = (await api.get(`/api/boards/${props.slug}/members`)).filter((m) => m.role === 'Teacher'); }
  catch (e) { error.value = e.message; }
}
function openTeachers() { showTeachers.value = true; loadTeachers(); }
async function demoteTeacher(t) {
  const ok = await confirmDialog.ask(tr('Make {p0} a student of “{p1}”? They stop seeing other students’ code.', { p0: t.displayName, p1: board.value.title }),
    { confirmLabel: tr('Make student') });
  if (!ok) return;
  try { await api.post(`/api/boards/${props.slug}/members/${t.userId}/make-student`); await loadTeachers(); await loadProgress(); }
  catch (e) { error.value = e.message; }
}
async function removeTeacher(t) {
  const ok = await confirmDialog.ask(tr('Remove {p0} from “{p1}”? They can rejoin as a teacher with the join code.', { p0: t.displayName, p1: board.value.title }),
    { confirmLabel: tr('Remove') });
  if (!ok) return;
  try { await api.del(`/api/boards/${props.slug}/members/${t.userId}`); await loadTeachers(); }
  catch (e) { error.value = e.message; }
}
async function leaveBoard() {
  const ok = await confirmDialog.ask(tr('Leave “{p0}”? You can rejoin with the join code.', { p0: board.value.title }), { confirmLabel: tr('Leave board') });
  if (!ok) return;
  try { await api.del(`/api/boards/${props.slug}/members/${auth.user.id}`); router.push('/boards'); }
  catch (e) { error.value = e.message; }
}
async function toggleHide(student) {
  await api.patch(`/api/boards/${props.slug}/members/${student.userId}`, { hiddenByTeacher: !student.hiddenByTeacher });
  await loadProgress();
}

const tagList = computed(() => (board.value?.tags ? board.value.tags.split(',') : []));
const editingTags = ref(false);
const tagsInput = ref('');
function startEditTags() { tagsInput.value = board.value.tags || ''; editingTags.value = true; }
async function saveTags() {
  try {
    board.value = await api.patch(`/api/boards/${props.slug}`, { tags: tagsInput.value });
    editingTags.value = false;
  } catch (e) { error.value = e.message; }
}

const settingsOpen = ref(false);

// Staff downloads: results workbook (verdict + score) and the students' source code as a ZIP.
const exportOpen = ref(false);
const exporting = ref(false);
// What the Download menu covers: everything, one group (0 = ungrouped) or one problem. The three downloads share it (?group= / ?problem=).
const exportScope = ref('');
const exportGroups = ref([]);
async function toggleExport() {
  exportOpen.value = !exportOpen.value;
  if (exportOpen.value && hasGroups.value && !exportGroups.value.length) {
    try { exportGroups.value = await api.get(`/api/boards/${props.slug}/groups`); } catch { /* the group choices just stay out */ }
  }
}
async function exportFile(path, fallbackName) {
  exportOpen.value = false;
  const [kind, id] = exportScope.value.split(':');
  const scope = kind === 'g' ? `group=${id}` : kind === 'p' ? `problem=${encodeURIComponent(id)}` : '';
  if (scope) path += (path.includes('?') ? '&' : '?') + scope;
  exporting.value = true;
  try { await downloadFile(`/api/boards/${props.slug}/export/${path}`, fallbackName); }
  catch (e) { error.value = e.message; }
  finally { exporting.value = false; }
}

async function deleteBoard() {
  const title = board.value.title;
  const slug = props.slug;
  try {
    await api.del(`/api/boards/${slug}`);
    router.push('/boards');
    undoToast.show(tr('"{title}" deleted.', { title }), async () => {
      await api.post(`/api/boards/${slug}/restore`);
      // Undo can fire well after we've already navigated to the boards list (a different
      // component instance whose own list we have no handle on) — a full reload is the
      // simplest way to guarantee the restored board actually reappears.
      window.location.reload();
    });
  } catch (e) { error.value = e.message; }
}

// Authoritative live-draft snapshot (server filters by visibility for students).
async function refreshDrafts() {
  if (!conn || conn.state !== 'Connected') return;
  try {
    const list = await conn.invoke('GetDrafts', board.value.id);
    for (const k of Object.keys(drafts)) delete drafts[k];
    for (const d of list || [])
      drafts[`${d.problemId}:${d.userId}`] = { code: d.code, updatedAt: d.updatedAt, authorName: d.authorName };
  } catch { /* ignore */ }
}

function onEsc(e) { if (e.key === 'Escape') showQr.value = false; }

onMounted(async () => {
  window.addEventListener('keydown', onEsc);
  try { await loadAll(); } catch (e) { error.value = e.message; return; }
  loadPendingProposals();

  conn = createBoardConnection();
  conn.on('progressChanged', scheduleRefresh);
  conn.on('wallChanged', () => { wallSignal.value++; refreshDrafts(); });
  conn.on('memberVisibilityChanged', () => { scheduleRefresh(); refreshDrafts(); });
  conn.on('examModeChanged', async () => { await loadAll(); refreshDrafts(); });
  conn.on('boardSettingsChanged', async () => {
    const was = board.value?.role;
    await loadAll();
    if (was && board.value && (was === 'Student') !== (board.value.role === 'Student')) window.location.reload();   // teacher ⇄ student: reconnect, so the page and its hub channels match the new role
  });
  conn.on('problemChanged', async () => {
    [problems.value, groups.value] = await Promise.all([api.get(`/api/boards/${props.slug}/problems`), api.get(`/api/boards/${props.slug}/groups`)]);
    scheduleRefresh();
  });
  conn.on('presence', (list) => { presence.value = list; });
  conn.on('draftUpdated', (d) => {
    drafts[`${d.problemId}:${d.userId}`] = { code: d.code, updatedAt: d.updatedAt, authorName: d.authorName };
  });
  try {
    await conn.start();
    await conn.invoke('JoinBoard', board.value.id);
    await refreshDrafts();
  } catch (e) { /* realtime is best-effort */ }
});

onBeforeUnmount(async () => {
  window.removeEventListener('keydown', onEsc);
  clearTimeout(refreshTimer);
  try { await conn?.invoke('LeaveBoard', board.value?.id); } catch {}
  await conn?.stop();
});
</script>

<template>
  <div class="max-w-7xl mx-auto px-4 py-6" v-if="board">
    <div class="flex flex-wrap items-center justify-between gap-x-4 gap-y-2 mb-1">
      <div>
        <h1 class="text-xl font-bold">{{ board.title }}</h1>
        <div v-if="!editingTags" class="flex flex-wrap items-center gap-1 mt-1">
          <span v-for="t in tagList" :key="t"
                class="text-[11px] px-1.5 py-0.5 rounded bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-400">{{ t }}</span>
          <button v-if="board.isOwner || auth.user?.isAdmin" @click="startEditTags" class="row-action-btn">
            <template v-if="tagList.length"><Icon name="pencil" /> {{ tr('Edit tags') }}</template><template v-else>{{ tr('+ Add tags') }}</template>
          </button>
        </div>
        <div v-else class="flex items-center gap-2 mt-1">
          <input v-model="tagsInput" :placeholder="tr('e.g. class-2026, semester-1')" :aria-label="tr('Tags')" @keyup.enter="saveTags"
                 class="text-xs border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-2 py-1 w-64" />
          <button @click="saveTags" class="row-action-btn row-action-btn--success">{{ tr('Save') }}</button>
          <button @click="editingTags = false" class="row-action-btn">{{ tr('Cancel') }}</button>
        </div>
      </div>
      <div class="text-sm text-slate-500 dark:text-slate-400 flex flex-wrap items-center gap-x-3 gap-y-1 whitespace-nowrap">
        <span v-if="presence.length"><span class="inline-block w-2 h-2 rounded-full bg-emerald-500 mr-1 align-middle"></span>{{ tr('{n} online', { n: presence.length }) }}</span>
        <span v-if="isStaff" data-tour="join-code" class="flex items-center gap-2">
          {{ tr('Join code:') }} <span class="font-mono font-semibold text-slate-700 dark:text-slate-200">{{ board.joinCode }}</span>
          <button @click="showQr = !showQr"
                  class="text-xs px-1.5 py-0.5 rounded border border-slate-300 dark:border-slate-700 hover:border-amber-400 dark:hover:border-amber-500">
            {{ tr('Show QR') }}
          </button>
        </span>
      </div>
    </div>
    <p v-if="error" role="alert" class="text-red-600 dark:text-red-400 text-sm">{{ tr(error) }}</p>

    <!-- Join QR: centered modal, with the code large enough to read from the back of a room -->
    <div v-if="isStaff && showQr" role="dialog" aria-modal="true" :aria-label="tr('Join code QR')" class="fixed inset-0 bg-black/50 flex items-center justify-center p-4 z-50"
         v-modal="() => (showQr = false)" @click.self="showQr = false">
      <div class="bg-white dark:bg-slate-900 border border-transparent dark:border-slate-800 rounded-xl w-full max-w-sm p-6 shadow-lg text-center relative">
        <button @click="showQr = false" class="absolute top-3 right-3 text-slate-500 dark:text-slate-400 hover:text-slate-700 dark:hover:text-slate-200" :aria-label="tr('Close')">✕</button>
        <h2 class="font-semibold mb-3">{{ board.title }}</h2>
        <QrCode :text="joinUrl" :size="260" />
        <p class="mt-3 text-xs text-slate-500 dark:text-slate-400">{{ tr('Scan to join instantly, or enter the code:') }}</p>
        <p class="mt-1 font-mono font-bold text-4xl tracking-widest text-slate-800 dark:text-slate-100 select-all">{{ board.joinCode }}</p>
      </div>
    </div>

    <div v-if="showTeachers" role="dialog" aria-modal="true" :aria-label="tr('Teachers')" class="fixed inset-0 bg-black/50 flex items-center justify-center p-4 z-40"
         v-modal="() => (showTeachers = false)" @click.self="showTeachers = false">
      <div class="bg-white dark:bg-slate-900 border border-transparent dark:border-slate-800 rounded-xl w-full max-w-md p-5 shadow-lg">
        <div class="flex items-center mb-3">
          <h2 class="font-semibold">{{ tr('Teachers') }}</h2>
          <button @click="showTeachers = false" class="ml-auto text-slate-500 dark:text-slate-400" :aria-label="tr('Close')">✕</button>
        </div>
        <ul class="divide-y divide-slate-100 dark:divide-slate-800">
          <li v-for="t in teachers" :key="t.userId" class="flex items-center gap-2 py-2 text-sm">
            <span class="flex-1 min-w-0 truncate">{{ t.displayName }}</span>
            <button @click="demoteTeacher(t)" class="row-action-btn">{{ tr('Make student') }}</button>
            <button @click="removeTeacher(t)" class="row-action-btn row-action-btn--danger">{{ tr('Remove') }}</button>
          </li>
          <li v-if="!teachers.length" class="py-2 text-sm text-slate-500 dark:text-slate-400">{{ tr('No other teachers on this board.') }}</li>
        </ul>
      </div>
    </div>

    <!-- Staff controls -->
    <div v-if="isStaff" class="relative flex flex-wrap items-center gap-2 my-4">
      <RouterLink :to="`/boards/${board.slug}/stats`"
                  class="px-3 py-1.5 rounded-lg text-sm font-medium border bg-white dark:bg-slate-900 text-slate-600 dark:text-slate-300 border-slate-300 dark:border-slate-700">
        <Icon name="chart" /> {{ tr('Statistics') }}
      </RouterLink>
      <RouterLink :to="`/boards/${board.slug}/submissions`"
                  class="px-3 py-1.5 rounded-lg text-sm font-medium border bg-white dark:bg-slate-900 text-slate-600 dark:text-slate-300 border-slate-300 dark:border-slate-700">
        <Icon name="file" /> {{ tr('Submissions') }}
      </RouterLink>
      <div class="sm:relative" v-click-outside="() => (exportOpen = false)">
        <button @click="toggleExport" :disabled="exporting" :aria-expanded="exportOpen"
                class="px-3 py-1.5 rounded-lg text-sm font-medium border bg-white dark:bg-slate-900 text-slate-600 dark:text-slate-300 border-slate-300 dark:border-slate-700 disabled:opacity-60">
          <template v-if="exporting">{{ tr('Preparing…') }}</template><template v-else><Icon name="download" /> {{ tr('Download') }}</template>
        </button>
        <div v-if="exportOpen"
             class="absolute inset-x-0 sm:inset-x-auto sm:left-0 z-50 mt-1 sm:w-80 bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-lg shadow-lg py-1">
          <label class="block px-3 pt-1.5 pb-2 text-[11px] text-slate-500 dark:text-slate-400">{{ tr('Download') }}
            <select v-model="exportScope" class="mt-0.5 w-full border border-slate-300 dark:border-slate-600 dark:bg-slate-800 rounded-lg px-2 py-1 text-sm text-slate-700 dark:text-slate-200">
              <option value="">{{ tr('All problems') }}</option>
              <optgroup v-if="exportGroups.length" :label="tr('Group')">
                <option v-for="g in exportGroups" :key="g.id" :value="'g:' + g.id">{{ g.title }}</option>
                <option value="g:0">{{ tr('Problems without a group') }}</option>
              </optgroup>
              <optgroup :label="tr('Problem')">
                <option v-for="p in problems" :key="p.id" :value="'p:' + p.slug">{{ p.title }}</option>
              </optgroup>
            </select>
          </label>
          <button @click="exportFile('results.xlsx', 'results.xlsx')"
                  class="w-full text-left px-3 py-2 text-sm text-slate-600 dark:text-slate-300 hover:bg-slate-50 dark:hover:bg-slate-800 flex items-center gap-2">
            <Icon name="table" /> {{ tr('Results (Excel)') }}
            <span class="block text-[11px] text-slate-500 dark:text-slate-400">{{ tr('Verdict, score and attempts per student and problem, plus every attempt') }}</span>
          </button>
          <button @click="exportFile('answers.zip?pick=best', 'answers.zip')"
                  class="w-full text-left px-3 py-2 text-sm text-slate-600 dark:text-slate-300 hover:bg-slate-50 dark:hover:bg-slate-800 flex items-center gap-2">
            <Icon name="folder" /> {{ tr('Answers (ZIP) — best attempt') }}
            <span class="block text-[11px] text-slate-500 dark:text-slate-400">{{ tr('Source code, one folder per problem, one file per student') }}</span>
          </button>
          <button @click="exportFile('answers.zip?pick=latest', 'answers.zip')"
                  class="w-full text-left px-3 py-2 text-sm text-slate-600 dark:text-slate-300 hover:bg-slate-50 dark:hover:bg-slate-800 flex items-center gap-2">
            <Icon name="folder" /> {{ tr('Answers (ZIP) — latest attempt') }}
          </button>
          <button @click="exportFile('answers.zip?pick=all', 'answers.zip')"
                  class="w-full text-left px-3 py-2 text-sm text-slate-600 dark:text-slate-300 hover:bg-slate-50 dark:hover:bg-slate-800 flex items-center gap-2">
            <Icon name="folder" /> {{ tr('Answers (ZIP) — all attempts') }}
            <span class="block text-[11px] text-slate-500 dark:text-slate-400">{{ tr('Every attempt as its own file: problem / student / 03-WA.cpp') }}</span>
          </button>
        </div>
      </div>

      <span v-if="boardExamLabels.length" class="text-xs font-semibold px-2 py-1 rounded-full bg-purple-100 text-purple-700 dark:bg-purple-500/15 dark:text-purple-300 sm:ml-auto"
            :title="tr('Exam settings for ungrouped problems')"><Icon name="lock" /> {{ boardExamLabels.map((l) => tr(l)).join(' · ') }}{{ hasGroups ? ' ' + tr('(ungrouped)') : '' }}</span>
      <div data-tour="board-settings" class="sm:relative" :class="boardExamLabels.length ? '' : 'sm:ml-auto'" v-click-outside="() => (settingsOpen = false)">
        <button @click="settingsOpen = !settingsOpen"
                class="px-3 py-1.5 rounded-lg text-sm font-medium border bg-white dark:bg-slate-900 text-slate-600 dark:text-slate-300 border-slate-300 dark:border-slate-700">
          <Icon name="settings" /> {{ tr('Settings') }}
        </button>
        <div v-if="settingsOpen"
             class="absolute inset-x-0 sm:inset-x-auto sm:right-0 z-50 mt-1 sm:w-72 bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-lg shadow-lg py-1">
          <fieldset v-if="board.isOwner || auth.user?.isAdmin" class="px-3 py-2 text-slate-600 dark:text-slate-300">
            <legend class="sr-only">{{ tr('Exam settings for ungrouped problems') }}</legend>
            <p class="text-[11px] text-slate-500 dark:text-slate-400 mb-1.5" aria-hidden="true">{{ tr('Exam settings for ungrouped problems') }}</p>
            <ExamOptions :model-value="board" @update:model-value="saveExam" />
          </fieldset>
          <RouterLink v-if="hasGroups" :to="`/boards/${board.slug}/problems`" @click="settingsOpen = false"
                      class="block px-3 pb-2 -mt-1 text-[11px] text-slate-500 dark:text-slate-400 hover:underline">
            {{ tr('Grouped problems use their group\'s settings — set them on the Problems page') }}
          </RouterLink>
          <button @click="toggleLecturing(); settingsOpen = false"
                  class="w-full text-left px-3 py-2 text-sm hover:bg-slate-50 dark:hover:bg-slate-800 flex items-center gap-2"
                  :class="board.lecturingMode ? 'text-sky-600 dark:text-sky-400 font-medium' : 'text-slate-600 dark:text-slate-300'">
            <Icon name="present" /> {{ board.lecturingMode ? tr('Lecturing ON — students see your code') : tr('Lecturing mode') }}
          </button>
          <button v-if="board.isOwner" @click="toggleProposals(); settingsOpen = false"
                  class="w-full text-left px-3 py-2 text-sm hover:bg-slate-50 dark:hover:bg-slate-800 flex items-center gap-2"
                  :class="board.allowProposals ? 'text-slate-600 dark:text-slate-300' : 'text-rose-600 dark:text-rose-400 font-medium'">
            <Icon name="bulb" /> {{ board.allowProposals ? tr('Students can propose problems') : tr('Proposals off') }}
          </button>
          <button v-if="board.isOwner" @click="setView('grid'); settingsOpen = false"
                  class="w-full text-left px-3 py-2 text-sm text-slate-600 dark:text-slate-300 hover:bg-slate-50 dark:hover:bg-slate-800 flex items-center gap-2">
            <Icon name="users" /> {{ tr('Manage students (grid)') }}
          </button>
          <RouterLink :to="`/boards/${board.slug}/live`" @click="settingsOpen = false"
                      class="flex items-center gap-2 px-3 py-2 text-sm text-slate-600 dark:text-slate-300 hover:bg-slate-50 dark:hover:bg-slate-800">
            <Icon name="video" /> {{ tr('Live code') }}
          </RouterLink>
          <RouterLink :to="`/boards/${board.slug}/plagiarism`" @click="settingsOpen = false"
                      class="flex items-center gap-2 px-3 py-2 text-sm text-slate-600 dark:text-slate-300 hover:bg-slate-50 dark:hover:bg-slate-800">
            <Icon name="search" /> {{ tr('Plagiarism check') }}
          </RouterLink>
          <button v-if="board.isOwner" @click="openTeachers(); settingsOpen = false"
                  class="w-full text-left px-3 py-2 text-sm text-slate-600 dark:text-slate-300 hover:bg-slate-50 dark:hover:bg-slate-800 flex items-center gap-2">
            <Icon name="users" /> {{ tr('Teachers') }}
          </button>
          <template v-if="board.role === 'Teacher'">
            <div class="border-t border-slate-100 dark:border-slate-800 my-1"></div>
            <button @click="settingsOpen = false; leaveBoard()"
                    class="w-full text-left px-3 py-2 text-sm text-rose-600 dark:text-rose-400 hover:bg-rose-50 dark:hover:bg-rose-500/10">
              {{ tr('Leave board') }}
            </button>
          </template>
          <template v-if="board.isOwner">
            <div class="border-t border-slate-100 dark:border-slate-800 my-1"></div>
            <button @click="deleteBoard"
                    class="w-full text-left px-3 py-2 text-sm text-rose-600 dark:text-rose-400 hover:bg-rose-50 dark:hover:bg-rose-500/10">
              <Icon name="trash" /> {{ tr('Delete board') }}
            </button>
          </template>
        </div>
      </div>
    </div>

    <!-- Student: exam-mode notice -->
    <div v-if="!isStaff && examProblems.length" class="my-4 text-sm bg-purple-50 text-purple-700 dark:bg-purple-500/10 dark:text-purple-300 rounded-lg px-3 py-2">
      <Icon name="lock" /> {{ examProblems.length === progress.problems.length
        ? tr('Other students’ work is hidden for every problem — you can’t see other students’ progress.')
        : tr('Other students’ work is hidden for {titles} — you can’t see other students’ progress there.', { titles: examProblems.map((p) => p.title).join(', ') }) }}
    </div>

    <!-- Student: live-coding session running -->
    <RouterLink v-if="!isStaff && board.lecturingMode" :to="`/boards/${board.slug}/live`"
                class="my-4 flex items-center gap-2 text-sm bg-sky-50 text-sky-700 dark:bg-sky-500/10 dark:text-sky-300 rounded-lg px-3 py-2 hover:bg-sky-100 dark:hover:bg-sky-500/15">
      <Icon name="video" /> {{ tr('The teacher is live-coding now — open the shared editor →') }}
    </RouterLink>

    <!-- Problems -->
    <RouterLink :to="`/boards/${board.slug}/problems`" data-tour="board-problems"
                class="my-4 flex items-center justify-between bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 rounded-xl px-4 py-3 hover:border-amber-400 dark:hover:border-amber-500">
      <span class="text-sm font-medium"><Icon name="file" /> {{ tr('Problems ({n})', { n: problems.length }) }}
        <span v-if="pendingProposals > 0" class="ml-1 text-[11px] px-1.5 py-0.5 rounded-full bg-amber-500 text-slate-900"
              :title="tr('{n} proposed problem(s) waiting for you', { n: pendingProposals })"><Icon name="bulb" /> {{ pendingProposals }}</span>
      </span>
      <span class="text-slate-500 dark:text-slate-400 text-sm">{{ isStaff ? tr('View & manage') : tr('Browse & solve') }} →</span>
    </RouterLink>

    <BoardContinue v-if="!isStaff" :board-slug="slug" />

    <!-- Live board -->
    <div class="flex flex-wrap items-center justify-between gap-2 mt-8 mb-2">
      <h2 class="font-semibold text-slate-600 dark:text-slate-300 text-sm max-sm:basis-full">{{ tr('Live progress') }}</h2>
      <select v-if="options.length" v-model="selectedGroup" :aria-label="tr('Group')"
              class="ml-auto min-w-0 max-w-full max-sm:flex-1 text-xs border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-2 py-1">
        <option v-for="o in options" :key="o.value" :value="o.value">
          {{ o.group ? (o.group.archived ? tr('Archive: {p0}', { p0: o.group.title }) : o.group.title) : o.value === 'none' ? tr('Ungrouped') : tr('All (without the archive)') }}
        </option>
      </select>
      <div data-tour="board-view" class="flex shrink-0 rounded-lg border border-slate-300 dark:border-slate-700 overflow-hidden text-xs">
        <button @click="setView('wall')" class="px-3 py-1"
                :class="view === 'wall' ? 'bg-amber-500 text-slate-900' : 'bg-white dark:bg-slate-900 text-slate-500 dark:text-slate-400'">{{ tr('Wall') }}</button>
        <button @click="setView('grid')" class="px-3 py-1 border-l border-slate-300 dark:border-slate-700"
                :class="view === 'grid' ? 'bg-amber-500 text-slate-900' : 'bg-white dark:bg-slate-900 text-slate-500 dark:text-slate-400'">{{ tr('Grid') }}</button>
      </div>
    </div>

    <PadletWall v-if="view === 'wall' && groupsLoaded"
      :board-slug="board.slug"
      :current-user-id="auth.user?.id"
      :refresh-signal="wallSignal"
      :group="selectedGroup"
      :shows="shows"
      :drafts="drafts" />

    <ProgressGrid v-else-if="view === 'grid'"
      :students="progress.students"
      :problems="shownProblems"
      :cells="progress.cells"
      :hints="progress.hints || []"
      :ip-flags="progress.ipFlags || []"
      :is-staff="progress.viewerIsStaff"
      :can-remove="board.isOwner"
      :current-user-id="auth.user?.id"
      :board-slug="slug"
      @toggle-hide="toggleHide"
      @make-teacher="makeTeacher"
      @remove="removeStudent" />

    <SubmissionView v-if="ltiSubmissionId" :submission-id="ltiSubmissionId" @close="ltiSubmissionId = null" />
  </div>
</template>
