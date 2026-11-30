<script setup>
import { tr } from '../lib/i18n';
import Icon from '../components/Icon.vue';
import { hasData } from '../lib/hasData';
import ImageUsagePanel from '../components/ImageUsagePanel.vue';
import { ref, onMounted, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { api } from '../lib/api';
import { useConfirmDialog } from '../stores/confirmDialog';
import MiniLineChart from '../components/MiniLineChart.vue';
import TopicBarChart from '../components/TopicBarChart.vue';
import TableViewToggle from '../components/TableViewToggle.vue';
import VerdictBadge from '../components/VerdictBadge.vue';
import SubmissionView from '../components/SubmissionView.vue';
import PlagiarismTable from '../components/PlagiarismTable.vue';
import SubmissionDiffView from '../components/SubmissionDiffView.vue';
import { useUrlQuery, lastPage } from '../lib/urlQuery';
import BulkAddPanel from '../components/BulkAddPanel.vue';
import { tableView } from '../lib/tableView';
import { useLiveRefresh } from '../lib/liveRefresh';
import DashboardToday from '../components/DashboardToday.vue';

const confirmDialog = useConfirmDialog();
const route = useRoute();
const router = useRouter();

const orgs = ref(null);
const orgId = ref(null);
const tabDefs = [['dashboard', 'Dashboard'], ['members', 'Members'], ['boards', 'Boards'], ['submissions', 'Submissions'], ['plagiarism', 'Plagiarism'], ['ai', 'AI settings'], ['lti', 'LTI']];
// Deep-linkable: /org-admin/members etc. — reload/share/bookmark lands on the same tab.
const tab = ref(tabDefs.some((t) => t[0] === route.params.tab) ? route.params.tab : 'dashboard');
const mobileTabsOpen = ref(false);
const err = ref('');

const summary = ref(null);
const dashboard = ref(null);
const topicStats = ref(null);
const today = ref(null);
const todayFailed = ref(false);
const checkedAt = ref('');
// A failed load clears the numbers and says so; an answer for an organization no longer selected is dropped.
async function loadToday() {
  const id = orgId.value;
  const r = await api.get(`/api/org-admin/${id}/dashboard/today`).catch(() => null);
  if (id !== orgId.value) return;
  today.value = r; todayFailed.value = !r;
  if (r) checkedAt.value = new Date().toLocaleTimeString();
}
const live = useLiveRefresh(async () => {
  const id = orgId.value;
  if (!id || tab.value !== 'dashboard') return;
  const d = await api.get(`/api/org-admin/${id}/dashboard`).catch(() => null);
  if (d && id === orgId.value) dashboard.value = d;
  await loadToday();
});

// granularity choice persists per-browser (not per-org) — same toggle regardless of which
// org you're looking at
const ENGAGEMENT_GRANULARITY_KEY = 'beecoding.orgAdmin.engagementGranularity';
const AI_GRANULARITY_KEY = 'beecoding.orgAdmin.aiGranularity';
const engagementGranularity = ref(localStorage.getItem(ENGAGEMENT_GRANULARITY_KEY) || 'week');   // 'hour' | 'day' | 'week'
const engagementStats = ref(null);
const aiGranularity = ref(localStorage.getItem(AI_GRANULARITY_KEY) || 'week');                    // 'day' | 'week' — AiUsage has no finer data than a day
const aiEngagementStats = ref(null);
const hintEffect = ref(null);
const hintEffectDays = ref(30);
const pct = (v) => (v == null ? '–' : `${v}%`);
const members = ref(null);
const invites = ref([]);              // offers waiting for the user to accept
const emailDomains = ref('');         // this org's auto-accept domains (comma separated)
const notice = ref('');
const boards = ref(null);
const plagiarismBoardId = ref(null);
const plagiarismProblemId = ref(null);   // null = every problem on the board
const plagiarismProblems = ref([]);
const plagiarismPairs = ref({ groups: [], pairs: [] });
const plagiarismLoading = ref(false);
const plagiarismViewSubmission = ref(null);
const plagiarismCompareData = ref(null);
const aiSettings = ref(null);
const aiSaving = ref(false);
const aiProvider = ref(null);
const aiProviderForm = ref({ apiKey: '', baseUrl: '', model: '', generateModel: '' });
const aiProviderSaving = ref(false);
const aiProviderMsg = ref('');
// This organization's own tuning + backup providers (used only while it has its own API key).
const aiExtras = ref(null);
const aiExtrasForm = ref({ maxTokens: '', reasoningEffort: '', fallbacks: [] });
const aiExtrasSaving = ref(false);
const aiExtrasMsg = ref('');
function fillAiExtras(x) {
  aiExtras.value = x;
  aiExtrasForm.value = {
    maxTokens: x.maxTokens ?? '', reasoningEffort: x.reasoningEffort || '',
    fallbacks: x.fallbacks.map((f) => ({ id: f.id, apiKey: '', keyPreview: f.keyPreview, baseUrl: f.baseUrl || '', model: f.model })),
  };
}
async function loadAiExtras() {
  try { fillAiExtras(await api.get(`/api/org-admin/${orgId.value}/ai-provider/extras`)); } catch (e) { err.value = e.message; }
}
function addAiFallback() { aiExtrasForm.value.fallbacks.push({ id: null, apiKey: '', keyPreview: null, baseUrl: '', model: '' }); }
async function saveAiExtras() {
  err.value = ''; aiExtrasSaving.value = true; aiExtrasMsg.value = '';
  try {
    const f = aiExtrasForm.value;
    fillAiExtras(await api.put(`/api/org-admin/${orgId.value}/ai-provider/extras`, {
      maxTokens: f.maxTokens === '' || f.maxTokens === null ? null : Number(f.maxTokens),
      reasoningEffort: f.reasoningEffort || null,
      fallbacks: f.fallbacks.map((x) => ({ id: x.id, apiKey: x.apiKey, baseUrl: x.baseUrl, model: x.model })),
    }));
    aiExtrasMsg.value = 'Saved.';
  } catch (e) { err.value = e.message; }
  finally { aiExtrasSaving.value = false; }
}

const newMemberEmail = ref('');
const newMemberRole = ref('Member');
const importingMembers = ref(false);
const memberImportResult = ref(null);

const bulkBoardOwnerEmail = ref('');
const bulkBoardTitles = ref('');
const bulkBoardBusy = ref(false);
const bulkBoardResult = ref(null);

const ltiPlatforms = ref(null);
const ltiToolConfig = ref(null);
const ltiEditing = ref(null);   // id of the platform being edited, or 'new'
const ltiForm = ref({});
const ltiCopyMsg = ref('');
const blankLtiForm = () => ({ name: '', issuer: '', clientId: '', deploymentIds: '', authLoginUrl: '', authTokenUrl: '', jwksUrl: '', enabled: true });

async function loadOrgs() {
  err.value = '';
  try {
    orgs.value = await api.get('/api/org-admin/mine');
    if (orgs.value.length && !orgId.value) {
      // Deep-linkable: /org-admin/<slug>/<tab> — reload/share/bookmark lands on the same
      // organization, not always back to the first one in the list.
      const wanted = orgs.value.find((o) => o.slug === route.params.slug);
      selectOrg((wanted || orgs.value[0]).id);
    }
  } catch (e) { err.value = e.message; }
}

function selectOrg(id) {
  orgId.value = id;
  summary.value = null; dashboard.value = null; today.value = null; todayFailed.value = false; checkedAt.value = ''; engagementStats.value = null; aiEngagementStats.value = null; topicStats.value = null; hintEffect.value = null;
  members.value = null; invites.value = []; notice.value = ''; boards.value = null; aiSettings.value = null; aiProvider.value = null; aiExtras.value = null; imageUsage.value = null;
  ltiPlatforms.value = null; ltiToolConfig.value = null; ltiEditing.value = null;
  const org = orgs.value?.find((o) => o.id === id);
  if (org && (route.params.slug !== org.slug || route.params.tab !== tab.value))
    router.replace({ path: `/org-admin/${org.slug}/${tab.value}`, query: route.query });
  loadTab(tab.value);
}

function switchTab(id) {
  mobileTabsOpen.value = false;
  if (id === tab.value) return;
  tab.value = id;
  const org = orgs.value?.find((o) => o.id === orgId.value);
  if (org) url.write();   // this tab's filters -> URL (and the path moves to the new tab)
  loadTab(id);
}
// Browser back/forward (or a direct link to /org-admin/<slug>/<tab>) changes route.params
// without going through switchTab/selectOrg — keep local state in sync.
watch(() => route.params.tab, (t) => {
  const id = tabDefs.some(([k]) => k === t) ? t : 'dashboard';
  if (id !== tab.value) { tab.value = id; url.read(); loadTab(id, true); }
});
watch(() => route.params.slug, (slug) => {
  const org = orgs.value?.find((o) => o.slug === slug);
  if (org && org.id !== orgId.value) selectOrg(org.id);
});
// `force` drops the cached submissions so they refetch with the filters just read from the URL.
function loadTab(id, force = false) {
  if (!orgId.value) return;
  if (force) submissionRows.value = null;
  loadSummary();
  if (id === 'dashboard') { if (dashboard.value) live.run(); else live.during(loadDashboard); }
  else if (id === 'members') { if (!members.value) loadMembers(); loadImageUsage(); }
  else if (id === 'boards' && !boards.value) loadBoards();
  else if (id === 'submissions') {
    if (!submissionRows.value) loadSubmissions();
    if (submissionUserId.value && !members.value) loadMembers();   // to name the member-filter chip
  }
  else if (id === 'plagiarism') {
    if (!boards.value) loadBoards();
    if (plagiarismBoardId.value) { loadPlagiarismProblems(); loadPlagiarism(); }   // ?board=&problem= from a shared link
  }
  else if (id === 'ai') {
    if (!aiSettings.value) loadAiSettings();
    if (!aiProvider.value) { loadAiProvider(); loadAiExtras(); }
  } else if (id === 'lti') {
    if (!ltiPlatforms.value) loadLtiPlatforms();
    if (!ltiToolConfig.value) loadLtiToolConfig();
  }
}

async function loadSummary() {
  try { summary.value = await api.get(`/api/org-admin/${orgId.value}/summary`); } catch (e) { err.value = e.message; }
}

async function loadDashboard() {
  err.value = '';
  try {
    const [d, topics] = await Promise.all([
      api.get(`/api/org-admin/${orgId.value}/dashboard`),
      api.get(`/api/org-admin/${orgId.value}/dashboard/topics?take=8`),
    ]);
    dashboard.value = d;
    topicStats.value = topics;
    await Promise.all([loadToday(), loadEngagement(), loadAiEngagement(), loadHintEffect()]);
  } catch (e) { err.value = e.message; }
}

function periodsFor(granularity) {
  return granularity === 'hour' ? 168 : granularity === 'day' ? 90 : 12;   // the server's own caps for hour/day, same as the platform dashboard
}
async function loadEngagement() {
  if (!orgId.value) return;
  err.value = '';
  try {
    engagementStats.value = await api.get(
      `/api/org-admin/${orgId.value}/dashboard/engagement?granularity=${engagementGranularity.value}&periods=${periodsFor(engagementGranularity.value)}`);
  } catch (e) { err.value = e.message; }
}
function setEngagementGranularity(g) {
  engagementGranularity.value = g;
  try { localStorage.setItem(ENGAGEMENT_GRANULARITY_KEY, g); } catch { /* ignore */ }
  loadEngagement();
}

async function loadHintEffect() {
  if (!orgId.value) return;
  try { hintEffect.value = await api.get(`/api/org-admin/${orgId.value}/dashboard/hint-effect?days=${hintEffectDays.value}`); } catch (e) { err.value = e.message; }
}

async function loadAiEngagement() {
  if (!orgId.value) return;
  err.value = '';
  try {
    aiEngagementStats.value = await api.get(
      `/api/org-admin/${orgId.value}/dashboard/ai-engagement?granularity=${aiGranularity.value}&periods=${periodsFor(aiGranularity.value)}`);
  } catch (e) { err.value = e.message; }
}
function setAiGranularity(g) {
  aiGranularity.value = g;
  try { localStorage.setItem(AI_GRANULARITY_KEY, g); } catch { /* ignore */ }
  loadAiEngagement();
}

const shortDate = (s) => new Date(`${s}T00:00:00Z`).toLocaleDateString(undefined, { month: 'short', day: 'numeric' });
const shortHour = (s) => new Date(s).toLocaleTimeString(undefined, { hour: 'numeric' });
const engagementLabel = (s) => (engagementGranularity.value === 'hour' ? shortHour(s) : shortDate(s));
const fmt = (n) => (n ?? 0).toLocaleString();
const activeUserPoints = () => (engagementStats.value || []).map((w) => ({ label: engagementLabel(w.periodStart), value: w.activeUsers }));
const submissionPoints = () => (engagementStats.value || []).map((w) => ({ label: engagementLabel(w.periodStart), value: w.submissions }));
const aiCallPoints = () => (aiEngagementStats.value || []).map((w) => ({ label: shortDate(w.periodStart), value: w.calls }));
const aiTokenPoints = () => (aiEngagementStats.value || []).map((w) => ({ label: shortDate(w.periodStart), value: w.totalTokens }));
const topicBarItems = () => (topicStats.value || []).map((t) => ({ label: t.tag, value: t.attempts, rate: t.acceptRate }));
const imageUsage = ref(null);
async function loadImageUsage() {
  try { imageUsage.value = await api.get(`/api/org-admin/${orgId.value}/image-usage`); } catch { /* the panel just stays hidden */ }
}
async function loadMembers() {
  err.value = '';
  try {
    const [m, inv, settings] = await Promise.all([
      api.get(`/api/org-admin/${orgId.value}/members`),
      api.get(`/api/org-admin/${orgId.value}/invites`),
      api.get(`/api/org-admin/${orgId.value}/settings`),
    ]);
    members.value = m; invites.value = inv; emailDomains.value = settings.emailDomains;
  } catch (e) { err.value = e.message; }
}
async function cancelInvite(i) {
  err.value = '';
  try { await api.del(`/api/org-admin/${orgId.value}/invites/${i.id}`); await loadMembers(); } catch (e) { err.value = e.message; }
}
async function addMember() {
  if (!newMemberEmail.value.trim()) return;
  err.value = ''; notice.value = '';
  try {
    const res = await api.post(`/api/org-admin/${orgId.value}/members`, { email: newMemberEmail.value.trim(), orgRole: newMemberRole.value });
    if (res?.invited) notice.value = tr('Invitation sent to {p0}. They become a member when they accept it.', { p0: res.email });
    newMemberEmail.value = '';
    await loadMembers();
  } catch (e) { err.value = e.message; }
}
async function changeMemberRole(m, role) {
  if (role === m.orgRole) return;
  err.value = '';
  try { await api.put(`/api/org-admin/${orgId.value}/members/${m.userId}`, { orgRole: role }); m.orgRole = role; }
  catch (e) { err.value = e.message; await loadMembers(); }
}
async function removeMember(m) {
  if (!(await confirmDialog.ask(tr('Remove "{p0}" from this organization?', { p0: m.displayName }), { confirmLabel: tr('Remove') }))) return;
  err.value = '';
  try { await api.del(`/api/org-admin/${orgId.value}/members/${m.userId}`); await loadMembers(); }
  catch (e) { err.value = e.message; }
}

async function importMembersCsv(ev) {
  const file = ev.target.files?.[0];
  ev.target.value = '';
  if (!file) return;
  err.value = ''; memberImportResult.value = null; importingMembers.value = true;
  try {
    const csv = await file.text();
    memberImportResult.value = await api.post(`/api/org-admin/${orgId.value}/members/import`, { csv });
    await loadMembers();
  } catch (e) { err.value = e.message; }
  finally { importingMembers.value = false; }
}

// ---- bulk add groups / problems to the selected boards ----
const selectedBoards = ref(new Set());
const bulkAdding = ref(false);
function toggleBoardSelect(slug) {
  const next = new Set(selectedBoards.value);
  next.has(slug) ? next.delete(slug) : next.add(slug);
  selectedBoards.value = next;
}
function selectAllBoards(checked) {
  selectedBoards.value = checked ? new Set((boards.value || []).map((b) => b.slug)) : new Set();
}

async function loadBoards() {
  err.value = '';
  try { boards.value = await api.get(`/api/org-admin/${orgId.value}/boards`); } catch (e) { err.value = e.message; }
}

async function loadPlagiarismProblems() {
  plagiarismProblems.value = [];
  if (!plagiarismBoardId.value) return;
  try { plagiarismProblems.value = await api.get(`/api/org-admin/${orgId.value}/plagiarism/problems?boardId=${plagiarismBoardId.value}`); }
  catch (e) { err.value = e.message; }
}
// A different board has different problems: start over on "all problems".
async function pickPlagiarismBoard() {
  plagiarismProblemId.value = null;
  await loadPlagiarismProblems();
  loadPlagiarism();
}
async function loadPlagiarism() {
  url.write();
  if (!plagiarismBoardId.value) { plagiarismPairs.value = { groups: [], pairs: [] }; return; }
  err.value = ''; plagiarismLoading.value = true;
  try {
    plagiarismPairs.value = await api.get(`/api/org-admin/${orgId.value}/plagiarism?boardId=${plagiarismBoardId.value}${plagiarismProblemId.value ? `&problemId=${plagiarismProblemId.value}` : ''}`);
  } catch (e) { err.value = e.message; }
  finally { plagiarismLoading.value = false; }
}

// ---- tags: editable here even though the org admin isn't a member of these boards —
// BoardsController.Update lets an org admin set Tags (only) on any board in their org ----
const editingBoardTagsSlug = ref(null);
const boardTagsInput = ref('');
function startEditBoardTags(b) { editingBoardTagsSlug.value = b.slug; boardTagsInput.value = b.tags || ''; }
async function saveBoardTags(b) {
  try {
    const updated = await api.patch(`/api/boards/${b.slug}`, { tags: boardTagsInput.value });
    b.tags = updated.tags;
    editingBoardTagsSlug.value = null;
  } catch (e) { err.value = e.message; }
}

// ---- submissions: this org's boards, plus practice submissions by this org's members ----
const submissionRows = ref(null);
const submissionQ = ref('');
const submissionVerdict = ref('');
const submissionSource = ref('');
const submissionUserId = ref(null);      // set when jumping here from a member row
const submissionUserLabel = ref('');     // that member's name, shown as an active filter chip
const submissionsPage = ref(1);
const submissionsPageSize = ref(50);
const submissionsTotal = ref(0);
const viewSubmission = ref(null);        // { id, source, authorName } | null

async function loadSubmissions() {
  err.value = '';
  url.write();
  try {
    const p = new URLSearchParams({ page: String(submissionsPage.value), pageSize: String(submissionsPageSize.value) });
    if (submissionQ.value.trim()) p.set('q', submissionQ.value.trim());
    if (submissionVerdict.value) p.set('verdict', submissionVerdict.value);
    if (submissionSource.value) p.set('source', submissionSource.value);
    if (submissionUserId.value) p.set('userId', submissionUserId.value);
    const result = await api.get(`/api/org-admin/${orgId.value}/submissions?${p}`);
    submissionRows.value = result.rows;
    submissionsTotal.value = result.total;
    const last = lastPage(result.total, submissionsPageSize.value);
    if (submissionsPage.value > last) { submissionsPage.value = last; await loadSubmissions(); }
  } catch (e) { err.value = e.message; }
}
function searchSubmissions() { submissionsPage.value = 1; loadSubmissions(); }
function submissionsPrevPage() { if (submissionsPage.value > 1) { submissionsPage.value--; loadSubmissions(); } }
function submissionsNextPage() { if (submissionsPage.value * submissionsPageSize.value < submissionsTotal.value) { submissionsPage.value++; loadSubmissions(); } }
function openSubmission(s) { viewSubmission.value = { id: s.id, source: s.source.toLowerCase(), authorName: s.userDisplayName }; }
function problemLink(s) {
  if (!s.problemSlug) return null;
  return s.source === 'Board' ? `/boards/${s.boardSlug}/problems/${s.problemSlug}` : `/practice/${s.problemSlug}`;
}
// A member filter arriving from the URL only carries the id — look the name up once members load.
const memberName = (id) => members.value?.find((m) => m.userId === id)?.displayName || `member #${id}`;
function clearSubmissionUserFilter() { submissionUserId.value = null; submissionUserLabel.value = ''; searchSubmissions(); }
function viewMemberSubmissions(m) {
  submissionUserId.value = m.userId;
  submissionUserLabel.value = m.displayName;
  mobileTabsOpen.value = false;
  tab.value = 'submissions';
  searchSubmissions();   // writes the URL (path + filters) and loads
}

async function bulkCreateBoards() {
  const titles = bulkBoardTitles.value.split('\n').map((t) => t.trim()).filter(Boolean);
  if (!bulkBoardOwnerEmail.value.trim() || !titles.length) return;
  err.value = ''; bulkBoardResult.value = null; bulkBoardBusy.value = true;
  try {
    bulkBoardResult.value = await api.post(`/api/org-admin/${orgId.value}/boards/bulk`, {
      ownerEmail: bulkBoardOwnerEmail.value.trim(), titles,
    });
    bulkBoardTitles.value = '';
    await loadBoards();
  } catch (e) { err.value = e.message; }
  finally { bulkBoardBusy.value = false; }
}

async function loadAiSettings() {
  err.value = '';
  try { aiSettings.value = await api.get(`/api/org-admin/${orgId.value}/ai-settings`); } catch (e) { err.value = e.message; }
}
async function saveAiSettings() {
  err.value = ''; aiSaving.value = true;
  try { aiSettings.value = await api.put(`/api/org-admin/${orgId.value}/ai-settings`, aiSettings.value); }
  catch (e) { err.value = e.message; }
  finally { aiSaving.value = false; }
}

async function loadAiProvider() {
  err.value = '';
  try {
    aiProvider.value = await api.get(`/api/org-admin/${orgId.value}/ai-provider`);
    aiProviderForm.value = { apiKey: '', baseUrl: aiProvider.value.baseUrl || '', model: aiProvider.value.model || '', generateModel: aiProvider.value.generateModel || '' };
  } catch (e) { err.value = e.message; }
}
async function saveAiProvider() {
  err.value = ''; aiProviderSaving.value = true; aiProviderMsg.value = '';
  try {
    aiProvider.value = await api.put(`/api/org-admin/${orgId.value}/ai-provider`, aiProviderForm.value);
    aiProviderForm.value.apiKey = '';
    aiProviderMsg.value = 'Saved.';
  } catch (e) { err.value = e.message; }
  finally { aiProviderSaving.value = false; }
}
async function clearAiProviderKey() {
  if (!(await confirmDialog.ask(tr('Clear this organization\'s saved API key? It will fall back to the platform default.'), { confirmLabel: tr('Clear') }))) return;
  err.value = '';
  try { await api.del(`/api/org-admin/${orgId.value}/ai-provider/api-key`); await loadAiProvider(); }
  catch (e) { err.value = e.message; }
}

async function loadLtiPlatforms() {
  err.value = '';
  try { ltiPlatforms.value = await api.get(`/api/org-admin/${orgId.value}/lti-platforms`); } catch (e) { err.value = e.message; }
}
async function loadLtiToolConfig() {
  try { ltiToolConfig.value = await api.get(`/api/org-admin/${orgId.value}/lti-platforms/tool-config`); } catch (e) { err.value = e.message; }
}
function startNewLtiPlatform() { ltiEditing.value = 'new'; ltiForm.value = blankLtiForm(); }
function startEditLtiPlatform(p) { ltiEditing.value = p.id; ltiForm.value = { ...p }; }
function cancelLtiEdit() { ltiEditing.value = null; }
async function saveLtiPlatform() {
  err.value = '';
  try {
    if (ltiEditing.value === 'new') await api.post(`/api/org-admin/${orgId.value}/lti-platforms`, ltiForm.value);
    else await api.put(`/api/org-admin/${orgId.value}/lti-platforms/${ltiEditing.value}`, ltiForm.value);
    ltiEditing.value = null;
    await loadLtiPlatforms();
  } catch (e) { err.value = e.message; }
}
async function deleteLtiPlatform(p) {
  if (!(await confirmDialog.ask(tr('Remove platform "{p0}"? Existing linked users/boards stay, but it can no longer launch.', { p0: p.name }), { confirmLabel: tr('Remove') }))) return;
  err.value = '';
  try { await api.del(`/api/org-admin/${orgId.value}/lti-platforms/${p.id}`); await loadLtiPlatforms(); }
  catch (e) { err.value = e.message; }
}
async function copyLtiValue(value) {
  try { await navigator.clipboard.writeText(value); ltiCopyMsg.value = 'Copied.'; setTimeout(() => (ltiCopyMsg.value = ''), 1500); }
  catch { /* clipboard permission denied — not worth surfacing an error for */ }
}

// URL normalization (missing/invalid slug or tab) happens inside selectOrg once the org
// list is known — see its router.replace check.
// Submissions filters/page and the plagiarism board live in the URL (?q=&page=&board=…) so a view
// survives refresh and can be shared. The path carries the org and tab, so pass it explicitly.
const url = useUrlQuery(() => {
  switch (tab.value) {
    case 'submissions': return {
      q: { ref: submissionQ, def: '' },
      source: { ref: submissionSource, def: '' },
      verdict: { ref: submissionVerdict, def: '' },
      userId: { ref: submissionUserId, def: null, int: true },
      page: { ref: submissionsPage, def: 1, int: true },
    };
    case 'plagiarism': return { board: { ref: plagiarismBoardId, def: null, int: true }, problem: { ref: plagiarismProblemId, def: null, int: true } };
    default: return {};
  }
}, {
  path: () => {
    const org = orgs.value?.find((o) => o.id === orgId.value);
    return org ? `/org-admin/${org.slug}/${tab.value}` : route.path;
  },
  active: () => route.params.tab === tab.value,
  onExternalChange: () => loadTab(tab.value, true),
});

onMounted(() => { url.read(); loadOrgs(); });
</script>

<template>
  <div class="max-w-7xl mx-auto px-4 py-8">
    <div class="flex items-center gap-3 mb-4">
      <h1 class="text-xl font-bold">{{ tr('Organization') }}</h1>
      <TableViewToggle class="ml-auto" />
    </div>

    <p v-if="err" role="alert" class="text-sm text-red-600 dark:text-red-400 mb-3">{{ err }}</p>

    <p v-if="orgs && !orgs.length" class="text-slate-500 dark:text-slate-400 text-sm">
      {{ tr('You don\'t administer any organization.') }}
    </p>

    <template v-else-if="orgs">
      <div class="flex items-center gap-3 mb-4 flex-wrap">
        <select :aria-label="tr('Organization')" v-if="orgs.length > 1" :value="orgId" @change="selectOrg(Number($event.target.value))"
                class="border border-slate-300 dark:border-slate-700 dark:bg-slate-800 rounded-lg px-2 py-1.5 text-sm">
          <option v-for="o in orgs" :key="o.id" :value="o.id">{{ o.name }}</option>
        </select>
        <h2 v-else class="font-semibold">{{ orgs[0]?.name }}</h2>
        <span v-if="summary" class="text-xs text-slate-500 dark:text-slate-400">
          {{ tr('{a} member(s) · {b} board(s)', { a: summary.memberCount, b: summary.boardCount }) }}
        </span>
      </div>

      <!-- mobile: current tab + dropdown; desktop: inline pill row -->
      <div class="mb-4">
        <button @click="mobileTabsOpen = !mobileTabsOpen"
                class="md:hidden w-full flex items-center justify-between gap-2 rounded-lg border border-slate-300 dark:border-slate-700 px-3 py-2 text-sm font-medium">
          {{ tr(tabDefs.find((t) => t[0] === tab)?.[1]) }}
          <svg viewBox="0 0 24 24" class="w-4 h-4 shrink-0 transition-transform" :class="{ 'rotate-180': mobileTabsOpen }"
               fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><path d="M6 9l6 6 6-6" /></svg>
        </button>
        <div :class="mobileTabsOpen ? 'flex' : 'hidden'"
             class="md:flex flex-col md:flex-row flex-wrap gap-1 mt-1 md:mt-0 pb-2 border-b border-slate-200 dark:border-slate-800 text-sm">
          <button v-for="t in tabDefs" :key="t[0]"
                  @click="switchTab(t[0])" class="whitespace-nowrap text-left md:text-center rounded-lg px-3 py-1.5"
                  :class="tab === t[0] ? 'bg-slate-800 text-white dark:bg-slate-600' : 'text-slate-500 dark:text-slate-400 hover:bg-slate-100 dark:hover:bg-slate-800/60'">
            {{ tr(t[1]) }}
          </button>
        </div>
      </div>

      <!-- Dashboard -->
      <section v-show="tab === 'dashboard'" class="space-y-5">
        <div class="flex items-center gap-3 text-xs text-slate-500 dark:text-slate-400">
          <button type="button" @click="live.during(loadDashboard)" class="row-action-btn">{{ tr('↻ refresh') }}</button>
          <span v-if="checkedAt">{{ tr('Checked at {time} · refreshes every minute', { time: checkedAt }) }}</span>
        </div>

        <DashboardToday :today="today" :failed="todayFailed" />

        <h2 v-if="dashboard" class="font-semibold text-sm">{{ tr('All time') }}</h2>

        <div v-if="dashboard" class="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-4 gap-3">
          <button type="button" @click="switchTab('members')" class="text-left border border-slate-200 dark:border-slate-800 rounded-xl p-4 hover:border-slate-300 dark:hover:border-slate-700">
            <div class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Members') }}</div>
            <div class="text-2xl font-bold">{{ fmt(dashboard.totalMembers) }}</div>
            <div class="text-[11px] text-slate-500 dark:text-slate-400 mt-0.5">
              {{ tr('{t} teacher · {s} student · {a} admin', { t: dashboard.teacherCount, s: dashboard.studentCount, a: dashboard.adminCount }) }}
            </div>
          </button>

          <button type="button" @click="switchTab('boards')" class="text-left border border-slate-200 dark:border-slate-800 rounded-xl p-4 hover:border-slate-300 dark:hover:border-slate-700">
            <div class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Boards') }}</div>
            <div class="text-2xl font-bold">{{ fmt(dashboard.totalBoards) }}</div>
            <div class="text-[11px] text-slate-500 dark:text-slate-400 mt-0.5">{{ tr('{n} problem(s)', { n: fmt(dashboard.totalProblems) }) }}</div>
          </button>

          <button type="button" @click="switchTab('submissions')" class="text-left border border-slate-200 dark:border-slate-800 rounded-xl p-4 hover:border-slate-300 dark:hover:border-slate-700">
            <div class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Submissions') }}</div>
            <div class="text-2xl font-bold">{{ fmt(dashboard.totalSubmissions) }}</div>
            <div class="text-[11px] text-slate-500 dark:text-slate-400 mt-0.5">
              {{ tr('{n}% accepted', { n: dashboard.totalSubmissions ? Math.round(100 * dashboard.acceptedSubmissions / dashboard.totalSubmissions) : 0 }) }}
            </div>
          </button>

          <button type="button" @click="switchTab('ai')" class="text-left border border-slate-200 dark:border-slate-800 rounded-xl p-4 hover:border-slate-300 dark:hover:border-slate-700">
            <div class="text-xs text-slate-500 dark:text-slate-400">{{ tr('AI calls today / this month') }}</div>
            <div class="text-2xl font-bold">{{ fmt(dashboard.aiToday.calls) }} / {{ fmt(dashboard.aiMonth.calls) }}</div>
            <div class="text-[11px] text-slate-500 dark:text-slate-400 mt-0.5">
              {{ tr('{a} / {b} tokens · across this org\'s members', { a: fmt(dashboard.aiToday.totalTokens), b: fmt(dashboard.aiMonth.totalTokens) }) }}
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
          <p v-else-if="aiEngagementStats" class="text-slate-500 dark:text-slate-400 text-sm">{{ tr('No AI usage in this window yet.') }}</p>
        </div>

        <div v-if="hintEffect">
          <div class="flex items-center gap-2 mb-1">
            <h3 class="font-semibold text-sm">{{ tr('Are AI hints helping?') }}</h3>
            <select v-model.number="hintEffectDays" @change="loadHintEffect" :aria-label="tr('Time window')"
                    class="ml-auto border border-slate-400 dark:border-slate-500 rounded-lg px-2 py-1 text-xs dark:bg-slate-800">
              <option :value="7">{{ tr('Last 7 days') }}</option><option :value="30">{{ tr('Last 30 days') }}</option><option :value="90">{{ tr('Last 90 days') }}</option>
            </select>
          </div>
          <p class="text-xs text-slate-500 dark:text-slate-400 mb-2">
            {{ tr('Per student and problem on this organization\'s boards that asked for a hint (no hint text is kept). Pairs solved before the first hint are left out. Students ask on the harder problems, so the “no hint” number is not a fair comparison — trust the speed numbers more.') }}
          </p>
          <p v-if="!hintEffect.pairs" class="text-sm text-slate-500 dark:text-slate-400">{{ tr('No hints on this organization\'s boards in this period yet.') }}</p>
          <dl v-else class="grid grid-cols-2 md:grid-cols-3 gap-3 text-sm">
            <div><dt class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Student–problem pairs') }}</dt><dd class="font-semibold">{{ hintEffect.pairs }} <span class="text-xs font-normal text-slate-500 dark:text-slate-400">({{ tr('{n} students', { n: hintEffect.students }) }})</span></dd></div>
            <div><dt class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Solved after a hint') }}</dt><dd class="font-semibold">{{ pct(hintEffect.solvedAfterPct) }}</dd></div>
            <div><dt class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Solved within 30 min') }}</dt><dd class="font-semibold">{{ pct(hintEffect.solvedWithin30MinPct) }}</dd></div>
            <div><dt class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Median time to solve') }}</dt><dd class="font-semibold">{{ hintEffect.medianMinutesToSolve == null ? '–' : hintEffect.medianMinutesToSolve + ' min' }}</dd></div>
            <div><dt class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Deep hints (level 3+), never solved') }}</dt><dd class="font-semibold">{{ hintEffect.deepStuck }}</dd></div>
            <div><dt class="text-xs text-slate-500 dark:text-slate-400">{{ tr('No hint, same problems: solved') }}</dt><dd class="font-semibold">{{ pct(hintEffect.baselineSolvedPct) }} <span class="text-xs font-normal text-slate-500 dark:text-slate-400">({{ hintEffect.baselinePairs }})</span></dd></div>
          </dl>
        </div>

        <div v-if="topicStats">
          <h2 class="font-semibold text-sm mb-1.5">{{ tr('Top topics by attempts') }}</h2>
          <TopicBarChart :items="topicBarItems()" />
        </div>
      </section>

      <!-- Members -->
      <section v-show="tab === 'members'">
        <div class="flex flex-wrap gap-2 mb-3">
          <input v-model="newMemberEmail" @keyup.enter="addMember" :placeholder="tr('Email of an existing BeeCoding account')" :aria-label="tr('Email of an existing BeeCoding account')"
                 class="flex-1 min-w-0 border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-2 text-sm" />
          <select v-model="newMemberRole" :aria-label="tr('Role')" class="border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-2 text-sm">
            <option value="Member">{{ tr('Member') }}</option>
            <option value="Admin">{{ tr('Admin') }}</option>
          </select>
          <button @click="addMember" class="text-sm bg-amber-500 text-slate-900 rounded-lg px-4 font-medium">{{ tr('Add') }}</button>
        </div>
        <p v-if="notice" class="text-xs text-emerald-600 dark:text-emerald-400 mb-3">{{ notice }}</p>

        <div class="border border-slate-200 dark:border-slate-800 rounded-xl p-3 mb-3">
          <h3 class="font-semibold text-xs text-slate-500 dark:text-slate-400 mb-1">{{ tr('Joining') }}</h3>
          <p class="text-[11px] text-slate-500 dark:text-slate-400 mb-2">
            {{ tr('Someone you add must accept an invitation first — as a member, you can see their practice activity. Accounts whose email is on one of the organization\'s domains are added at once instead. The platform admin sets those domains (none = always invite, the usual choice when several departments share one university domain).') }}
          </p>
          <p class="text-xs">
            <template v-if="emailDomains">{{ tr('Auto-accepted domains:') }} <b>{{ emailDomains }}</b></template>
            <template v-else>{{ tr('No domains set — everyone is invited.') }}</template>
            <span class="text-slate-500 dark:text-slate-400"> {{ tr('(set by the platform admin)') }}</span>
          </p>
        </div>

        <div v-if="invites.length" class="border border-slate-200 dark:border-slate-800 rounded-xl p-3 mb-3">
          <h3 class="font-semibold text-xs text-slate-500 dark:text-slate-400 mb-1">{{ tr('Waiting for an answer ({n})', { n: invites.length }) }}</h3>
          <ul class="divide-y divide-slate-100 dark:divide-slate-800">
            <li v-for="i in invites" :key="i.id" class="py-1.5 flex items-center gap-2 text-sm">
              <span class="flex-1 min-w-0 truncate">{{ i.displayName }} <span class="text-xs text-slate-500 dark:text-slate-400">· {{ i.email }} · {{ i.orgRole.toLowerCase() }}</span></span>
              <button @click="cancelInvite(i)" class="row-action-btn">{{ tr('Cancel') }}</button>
            </li>
          </ul>
        </div>

        <div class="border border-slate-200 dark:border-slate-800 rounded-xl p-3 mb-3">
          <h3 class="font-semibold text-xs text-slate-500 dark:text-slate-400 mb-1">{{ tr('Bulk add (CSV)') }}</h3>
          <p class="text-[11px] text-slate-500 dark:text-slate-400 mb-2">
            {{ tr('Header row with an “email” column (optional “role”: Member/Admin, default Member). Only existing BeeCoding accounts can be added — have others register first. Accounts outside this organization\'s domains are invited, not added.') }}
          </p>
          <input type="file" accept="text/csv,.csv" :aria-label="tr('CSV file of members')" @change="importMembersCsv" :disabled="importingMembers" class="text-sm" />
          <p v-if="importingMembers" class="text-xs text-slate-500 dark:text-slate-400 mt-2">{{ tr('Importing…') }}</p>
          <div v-if="memberImportResult" class="mt-2 text-xs space-y-1">
            <p class="text-emerald-600 dark:text-emerald-400">
              {{ tr('Added {a} · Invited {b} · Skipped {c} · Errors {d}', { a: memberImportResult.added, b: memberImportResult.invited, c: memberImportResult.skipped, d: memberImportResult.errors }) }}
            </p>
            <ul class="space-y-0.5">
              <li v-for="(row, i) in memberImportResult.rows.filter((r) => r.message)" :key="i" class="text-slate-500 dark:text-slate-400">
                {{ row.email }}: {{ row.message }}
              </li>
            </ul>
          </div>
        </div>

        <!-- mobile: cards -->
        <div v-if="tableView === 'card'" class="space-y-2">
          <div v-for="m in members" :key="m.userId" class="border border-slate-200 dark:border-slate-800 rounded-xl p-3">
            <div class="flex items-start justify-between gap-2">
              <div class="min-w-0">
                <div class="font-medium text-sm truncate">{{ m.displayName }}</div>
                <div class="text-[11px] text-slate-500 dark:text-slate-400 truncate">{{ m.email }}</div>
              </div>
              <div class="flex items-center gap-1 shrink-0">
                <button @click="viewMemberSubmissions(m)" class="row-action-btn">{{ tr('Submissions') }}</button>
                <button @click="removeMember(m)" class="row-action-btn row-action-btn--danger">{{ tr('Remove') }}</button>
              </div>
            </div>
            <div class="flex items-center gap-2 mt-2">
              <select :aria-label="tr('Role')" :value="m.orgRole" @change="changeMemberRole(m, $event.target.value)"
                      class="text-[11px] border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded px-1 py-0.5">
                <option value="Member">{{ tr('Member') }}</option>
                <option value="Admin">{{ tr('Admin') }}</option>
              </select>
              <span class="text-[11px] text-slate-500 dark:text-slate-400">{{ tr('joined {when}', { when: new Date(m.joinedAt).toLocaleDateString() }) }}</span>
            </div>
          </div>
          <p v-if="members && !members.length" class="text-slate-500 dark:text-slate-400 text-sm">{{ tr('No members yet.') }}</p>
        </div>

        <!-- desktop: table -->
        <div v-if="tableView === 'table'" class="overflow-x-auto">
          <table class="w-full text-sm">
            <thead>
              <tr class="text-xs text-left text-slate-500 dark:text-slate-400 border-b border-slate-200 dark:border-slate-800">
                <th class="font-normal py-1.5 pr-3">{{ tr('Name / email') }}</th><th class="font-normal pr-3">{{ tr('Role') }}</th>
                <th class="font-normal pr-3">{{ tr('Joined') }}</th><th class="font-normal pr-3"></th>
              </tr>
            </thead>
            <tbody class="[&_td]:py-1.5 [&_td]:pr-3">
              <tr v-for="m in members" :key="m.userId" class="border-b border-slate-100 dark:border-slate-800/60">
                <td><div class="font-medium">{{ m.displayName }}</div><div class="text-[11px] text-slate-500 dark:text-slate-400">{{ m.email }}</div></td>
                <td>
                  <select :aria-label="tr('Role')" :value="m.orgRole" @change="changeMemberRole(m, $event.target.value)"
                          class="text-[11px] border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded px-1 py-0.5">
                    <option value="Member">{{ tr('Member') }}</option>
                    <option value="Admin">{{ tr('Admin') }}</option>
                  </select>
                </td>
                <td class="text-[11px] text-slate-500 dark:text-slate-400">{{ new Date(m.joinedAt).toLocaleDateString() }}</td>
                <td class="whitespace-nowrap">
                  <button @click="viewMemberSubmissions(m)" class="row-action-btn">{{ tr('Submissions') }}</button>
                  <button @click="removeMember(m)" class="row-action-btn row-action-btn--danger">{{ tr('Remove') }}</button>
                </td>
              </tr>
              <tr v-if="members && !members.length"><td colspan="4" class="text-slate-500 dark:text-slate-400 py-3">{{ tr('No members yet.') }}</td></tr>
            </tbody>
          </table>
        </div>
      </section>

      <!-- (still the Members tab: what the members' statement pictures take up) -->
      <section v-show="tab === 'members'">
        <ImageUsagePanel :usage="imageUsage" :title="tr('Members\' statement pictures')" />
      </section>

      <!-- Boards -->
      <section v-show="tab === 'boards'">
        <div class="border border-slate-200 dark:border-slate-800 rounded-xl p-3 mb-3">
          <h3 class="font-semibold text-xs text-slate-500 dark:text-slate-400 mb-1">{{ tr('Bulk-create boards') }}</h3>
          <p class="text-[11px] text-slate-500 dark:text-slate-400 mb-2">
            {{ tr('One title per line — e.g. 13 session boards for one course. The owner must already have a Teacher account and be a member of this org (or have an email on one of its domains) — invite them on the Members tab first.') }}
          </p>
          <input v-model="bulkBoardOwnerEmail" :placeholder="tr('Owner\'s email (existing Teacher account)')" :aria-label="tr('Owner\'s email (existing Teacher account)')"
                 class="w-full mb-2 border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5 text-sm" />
          <textarea v-model="bulkBoardTitles" rows="4" placeholder="Session 1&#10;Session 2&#10;Session 3" aria-label="Session 1&#10;Session 2&#10;Session 3"
                    class="w-full mb-2 border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5 text-sm font-mono"></textarea>
          <button @click="bulkCreateBoards" :disabled="bulkBoardBusy || !bulkBoardOwnerEmail.trim() || !bulkBoardTitles.trim()"
                  class="bg-amber-500 hover:bg-amber-400 text-slate-900 rounded-lg px-4 py-1.5 text-sm font-medium disabled:opacity-50">
            {{ bulkBoardBusy ? tr('Creating…') : tr('Create boards') }}
          </button>
          <div v-if="bulkBoardResult" class="mt-2 text-xs space-y-1">
            <p class="text-emerald-600 dark:text-emerald-400">
              {{ tr('Created {a} · Errors {b}', { a: bulkBoardResult.created, b: bulkBoardResult.errors }) }}
            </p>
            <ul class="space-y-0.5">
              <li v-for="(row, i) in bulkBoardResult.rows.filter((r) => r.message)" :key="i" class="text-slate-500 dark:text-slate-400">
                {{ row.title }}: {{ row.message }}
              </li>
            </ul>
          </div>
        </div>

        <div v-if="boards?.length" class="flex items-center gap-2 mb-2 text-sm flex-wrap">
          <label class="flex items-center gap-1.5 text-xs text-slate-500 dark:text-slate-400">
            <input type="checkbox" :checked="selectedBoards.size === boards.length" @change="selectAllBoards($event.target.checked)" /> {{ tr('Select all') }}
          </label>
          <template v-if="selectedBoards.size">
            <span>{{ tr('{n} selected', { n: selectedBoards.size }) }}</span>
            <button @click="bulkAdding = true" class="bg-amber-500 hover:bg-amber-400 text-slate-900 rounded-lg px-3 py-1 text-xs font-medium">
              <Icon name="plus" /> {{ tr('Add groups / problems') }}
            </button>
          </template>
        </div>
        <BulkAddPanel v-if="bulkAdding" :slugs="[...selectedBoards]" :bank-url="`/api/org-admin/${orgId}/bank`"
                      :add-url="`/api/org-admin/${orgId}/boards/bulk-add`" @done="loadBoards" @close="bulkAdding = false" />

        <!-- mobile: cards -->
        <div v-if="tableView === 'card'" class="space-y-2">
          <div v-for="b in boards" :key="b.id" class="border border-slate-200 dark:border-slate-800 rounded-xl p-3">
            <div class="font-medium text-sm flex items-center gap-2">
              <input type="checkbox" :checked="selectedBoards.has(b.slug)" @change="toggleBoardSelect(b.slug)" class="shrink-0" />{{ b.title }}
            </div>
            <div class="text-[11px] text-slate-500 dark:text-slate-400">{{ b.ownerEmail }}</div>
            <div class="text-[11px] text-slate-500 dark:text-slate-400 mt-0.5">
              {{ tr('{a} student(s) · {b} problem(s) · created {when}', { a: b.memberCount, b: b.problemCount, when: new Date(b.createdAt).toLocaleDateString() }) }}
            </div>
            <div v-if="editingBoardTagsSlug === b.slug" class="flex items-center gap-1 mt-1.5">
              <input v-model="boardTagsInput" :placeholder="tr('e.g. semester-1, class-a')" :aria-label="tr('Tags')" @keyup.enter="saveBoardTags(b)"
                     class="flex-1 text-xs border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded px-2 py-1" />
              <button @click="saveBoardTags(b)" class="row-action-btn row-action-btn--success">{{ tr('Save') }}</button>
              <button @click="editingBoardTagsSlug = null" class="row-action-btn">{{ tr('Cancel') }}</button>
            </div>
            <div v-else class="flex flex-wrap items-center gap-1 mt-1.5">
              <span v-for="t in (b.tags ? b.tags.split(',') : [])" :key="t"
                    class="text-[11px] px-1.5 py-0.5 rounded bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-400">{{ t }}</span>
              <button @click="startEditBoardTags(b)" class="row-action-btn"><template v-if="b.tags"><Icon name="pencil" /> {{ tr('Edit tags') }}</template><template v-else>{{ tr('+ Add tags') }}</template></button>
            </div>
          </div>
          <p v-if="boards && !boards.length" class="text-slate-500 dark:text-slate-400 text-sm">{{ tr('No boards yet.') }}</p>
        </div>

        <!-- desktop: table -->
        <div v-if="tableView === 'table'" class="overflow-x-auto">
          <table class="w-full text-sm">
            <thead>
              <tr class="text-xs text-left text-slate-500 dark:text-slate-400 border-b border-slate-200 dark:border-slate-800">
                <th class="font-normal py-1.5 pr-3">
                  <input type="checkbox" :checked="!!boards?.length && selectedBoards.size === boards.length" @change="selectAllBoards($event.target.checked)" />
                </th>
                <th class="font-normal py-1.5 pr-3">{{ tr('Title') }}</th><th class="font-normal pr-3">{{ tr('Owner') }}</th>
                <th class="font-normal pr-3">{{ tr('Students') }}</th><th class="font-normal pr-3">{{ tr('Problems') }}</th><th class="font-normal pr-3">{{ tr('Created') }}</th>
                <th class="font-normal pr-3">{{ tr('Tags') }}</th>
              </tr>
            </thead>
            <tbody class="[&_td]:py-1.5 [&_td]:pr-3">
              <tr v-for="b in boards" :key="b.id" class="border-b border-slate-100 dark:border-slate-800/60">
                <td><input type="checkbox" :checked="selectedBoards.has(b.slug)" @change="toggleBoardSelect(b.slug)" /></td>
                <td class="font-medium">{{ b.title }}</td>
                <td class="text-[11px] text-slate-500 dark:text-slate-400">{{ b.ownerEmail }}</td>
                <td class="tabular-nums">{{ b.memberCount }}</td>
                <td class="tabular-nums">{{ b.problemCount }}</td>
                <td class="text-[11px] text-slate-500 dark:text-slate-400">{{ new Date(b.createdAt).toLocaleDateString() }}</td>
                <td class="min-w-48">
                  <div v-if="editingBoardTagsSlug === b.slug" class="flex items-center gap-1">
                    <input v-model="boardTagsInput" :placeholder="tr('e.g. semester-1, class-a')" :aria-label="tr('Tags')" @keyup.enter="saveBoardTags(b)"
                           class="flex-1 text-xs border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded px-2 py-1" />
                    <button @click="saveBoardTags(b)" class="row-action-btn row-action-btn--success">{{ tr('Save') }}</button>
                    <button @click="editingBoardTagsSlug = null" class="row-action-btn">{{ tr('Cancel') }}</button>
                  </div>
                  <div v-else class="flex flex-wrap items-center gap-1">
                    <span v-for="t in (b.tags ? b.tags.split(',') : [])" :key="t"
                          class="text-[11px] px-1.5 py-0.5 rounded bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-400">{{ t }}</span>
                    <button @click="startEditBoardTags(b)" class="row-action-btn"><template v-if="b.tags"><Icon name="pencil" /> {{ tr('Edit') }}</template><template v-else>{{ tr('+ Add') }}</template></button>
                  </div>
                </td>
              </tr>
              <tr v-if="boards && !boards.length"><td colspan="7" class="text-slate-500 dark:text-slate-400 py-3">{{ tr('No boards yet.') }}</td></tr>
            </tbody>
          </table>
        </div>
      </section>

      <!-- Submissions -->
      <section v-show="tab === 'submissions'">
        <div class="flex flex-wrap items-center gap-2 mb-3">
          <input v-model="submissionQ" @keyup.enter="searchSubmissions" :placeholder="tr('Search student, email, problem, or board…')" :aria-label="tr('Search student, email, problem, or board…')"
                 class="flex-1 min-w-0 border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-2 text-sm" />
          <select v-model="submissionSource" @change="searchSubmissions"
                  class="border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-2 py-2 text-sm" :aria-label="tr('Board + Practice')">
            <option value="">{{ tr('Board + Practice') }}</option>
            <option value="board">{{ tr('Board only') }}</option>
            <option value="practice">{{ tr('Practice only') }}</option>
          </select>
          <select v-model="submissionVerdict" @change="searchSubmissions"
                  class="border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-2 py-2 text-sm" :aria-label="tr('Any verdict')">
            <option value="">{{ tr('Any verdict') }}</option>
            <option value="Accepted">{{ tr('Accepted') }}</option>
            <option value="WrongAnswer">{{ tr('Wrong answer') }}</option>
            <option value="TimeLimit">{{ tr('Time limit') }}</option>
            <option value="MemoryLimit">{{ tr('Memory limit') }}</option>
            <option value="RuntimeError">{{ tr('Runtime error') }}</option>
            <option value="CompileError">{{ tr('Compile error') }}</option>
          </select>
          <button @click="searchSubmissions" class="text-sm bg-slate-800 dark:bg-slate-700 text-white rounded-lg px-4">{{ tr('Search') }}</button>
          <button @click="loadSubmissions" class="text-xs text-slate-500 dark:text-slate-400">{{ tr('↻ refresh') }}</button>
        </div>
        <div v-if="submissionUserId" class="flex items-center gap-2 mb-3 text-xs">
          <span class="text-slate-500 dark:text-slate-400">{{ tr('Filtered to') }}</span>
          <span class="px-2 py-0.5 rounded-full bg-slate-100 dark:bg-slate-800">{{ submissionUserLabel || memberName(submissionUserId) }}</span>
          <button @click="clearSubmissionUserFilter" class="row-action-btn">{{ tr('✕ clear') }}</button>
        </div>

        <!-- mobile: cards -->
        <div v-if="tableView === 'card'" class="space-y-2">
          <button v-for="s in submissionRows" :key="`${s.source}-${s.id}`" @click="openSubmission(s)"
                  class="w-full text-left border border-slate-200 dark:border-slate-800 rounded-xl p-3">
            <div class="flex items-center justify-between gap-2 mb-1">
              <VerdictBadge :verdict="s.verdict" small />
              <span class="text-[11px] text-slate-500 dark:text-slate-400 whitespace-nowrap">{{ new Date(s.createdAt).toLocaleString() }}</span>
            </div>
            <div class="text-sm font-medium">
              <RouterLink v-if="problemLink(s)" :to="problemLink(s)" @click.stop
                          class="hover:underline hover:text-amber-600 dark:hover:text-amber-400">{{ s.problemTitle }}</RouterLink>
              <template v-else>{{ s.problemTitle }}</template>
            </div>
            <div class="text-[11px] text-slate-500 dark:text-slate-400 mt-0.5">
              {{ s.userDisplayName }} ({{ s.userEmail }}) · {{ s.source === 'Board' ? s.boardTitle : tr('Practice') }}
            </div>
          </button>
          <p v-if="submissionRows && !submissionRows.length" class="text-slate-500 dark:text-slate-400 text-sm">{{ tr('No submissions.') }}</p>
        </div>

        <!-- desktop: table -->
        <div v-if="tableView === 'table'" class="overflow-x-auto">
          <table class="w-full text-sm">
            <thead>
              <tr class="text-xs text-left text-slate-500 dark:text-slate-400 border-b border-slate-200 dark:border-slate-800">
                <th class="font-normal py-1.5 pr-3">{{ tr('When') }}</th><th class="font-normal pr-3">{{ tr('Student') }}</th>
                <th class="font-normal pr-3">{{ tr('Problem') }}</th><th class="font-normal pr-3">{{ tr('Board / Source') }}</th>
                <th class="font-normal pr-3">{{ tr('Verdict') }}</th><th class="font-normal pr-3">{{ tr('Score') }}</th>
                <th class="font-normal pr-3">{{ tr('Runtime') }}</th><th class="font-normal pr-3">{{ tr('Lang') }}</th>
              </tr>
            </thead>
            <tbody class="[&_td]:py-1.5 [&_td]:pr-3">
              <tr v-for="s in submissionRows" :key="`${s.source}-${s.id}`" @click="openSubmission(s)" tabindex="0" @keydown.enter.self="openSubmission(s)"
                  class="border-b border-slate-100 dark:border-slate-800/60 cursor-pointer hover:bg-slate-50 dark:hover:bg-slate-800/40">
                <td class="text-[11px] text-slate-500 dark:text-slate-400 whitespace-nowrap">{{ new Date(s.createdAt).toLocaleString() }}</td>
                <td><div class="font-medium">{{ s.userDisplayName }}</div><div class="text-[11px] text-slate-500 dark:text-slate-400">{{ s.userEmail }}</div></td>
                <td>
                  <RouterLink v-if="problemLink(s)" :to="problemLink(s)" @click.stop
                              class="hover:underline hover:text-amber-600 dark:hover:text-amber-400">{{ s.problemTitle }}</RouterLink>
                  <template v-else>{{ s.problemTitle }}</template>
                </td>
                <td class="text-[11px] text-slate-500 dark:text-slate-400">{{ s.source === 'Board' ? s.boardTitle : tr('Practice') }}</td>
                <td><VerdictBadge :verdict="s.verdict" small /></td>
                <td class="tabular-nums">{{ Math.round(s.score * 100) }}%</td>
                <td class="text-[11px] text-slate-500 dark:text-slate-400 tabular-nums">{{ s.runtimeMs }}ms</td>
                <td class="text-[11px] text-slate-500 dark:text-slate-400">{{ s.language || '—' }}</td>
              </tr>
              <tr v-if="submissionRows && !submissionRows.length"><td colspan="8" class="text-slate-500 dark:text-slate-400 py-3">{{ tr('No submissions.') }}</td></tr>
            </tbody>
          </table>
        </div>
        <div v-if="submissionsTotal" class="flex items-center gap-3 mt-3 text-sm">
          <span class="text-slate-500 dark:text-slate-400">
            {{ (submissionsPage - 1) * submissionsPageSize + 1 }}–{{ Math.min(submissionsPage * submissionsPageSize, submissionsTotal) }} of {{ submissionsTotal }}
          </span>
          <div class="ml-auto flex gap-2">
            <button @click="submissionsPrevPage" :disabled="submissionsPage === 1"
                    class="px-3 py-1 rounded-lg border border-slate-300 dark:border-slate-700 disabled:opacity-40">{{ tr('Prev') }}</button>
            <button @click="submissionsNextPage" :disabled="submissionsPage * submissionsPageSize >= submissionsTotal"
                    class="px-3 py-1 rounded-lg border border-slate-300 dark:border-slate-700 disabled:opacity-40">{{ tr('Next') }}</button>
          </div>
        </div>

        <SubmissionView v-if="viewSubmission" :submission-id="viewSubmission.id" :source="viewSubmission.source"
                        :author-name="viewSubmission.authorName" @close="viewSubmission = null" />
      </section>

      <!-- Plagiarism -->
      <section v-show="tab === 'plagiarism'">
        <div class="flex items-center gap-2 mb-3">
          <select :aria-label="tr('Board')" v-model="plagiarismBoardId" @change="pickPlagiarismBoard"
                  class="border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-2 py-2 text-sm">
            <option :value="null">{{ tr('Pick a board…') }}</option>
            <option v-for="b in boards" :key="b.id" :value="b.id">{{ b.title }}</option>
          </select>
        <select :aria-label="tr('Problem')" v-if="plagiarismBoardId" v-model="plagiarismProblemId" @change="loadPlagiarism"
                class="border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-2 py-2 text-sm max-w-xs">
          <option :value="null">{{ tr('All problems') }}</option>
          <option v-for="p in plagiarismProblems" :key="p.id" :value="p.id">{{ p.title }}</option>
        </select>
        </div>
        <PlagiarismTable :result="plagiarismPairs" :loading="plagiarismLoading" :idle="!plagiarismBoardId" @view="plagiarismViewSubmission = $event"
                         @compare="plagiarismCompareData = $event" />
        <SubmissionView v-if="plagiarismViewSubmission" :submission-id="plagiarismViewSubmission.id"
                        :author-name="plagiarismViewSubmission.authorName" @close="plagiarismViewSubmission = null" />
        <SubmissionDiffView v-if="plagiarismCompareData" :submission-a-id="plagiarismCompareData.submissionAId"
                             :submission-b-id="plagiarismCompareData.submissionBId" :label-a="plagiarismCompareData.userAName"
                             :label-b="plagiarismCompareData.userBName" @close="plagiarismCompareData = null" />
      </section>

      <!-- AI settings -->
      <section v-show="tab === 'ai'" class="max-w-sm space-y-3">
        <p class="text-xs text-slate-500 dark:text-slate-400">
          {{ tr('These settings only take effect once your organization has its own AI API key') }}
          <em>{{ tr('and') }}</em> {{ tr('base URL set below — until then, your members use (and are bound by) the platform\'s own pause and quota, and this quota field is ignored. Bring your own key and this org becomes independent of the platform\'s pause entirely.') }}
        </p>
        <template v-if="aiSettings">
          <label class="flex items-center gap-2 text-sm">
            <input type="checkbox" v-model="aiSettings.paused" /> {{ tr('Pause AI for this organization') }}
          </label>
          <input v-if="aiSettings.paused" v-model="aiSettings.pausedReason" :placeholder="tr('Reason (shown to users)')" :aria-label="tr('Reason (shown to users)')"
                 class="w-full border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5 text-sm" />
          <label class="flex items-center gap-2 text-sm">{{ tr('Daily quota — students') }}
            <input v-model.number="aiSettings.dailyQuotaStudent" type="number" min="0"
                   class="w-20 border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded px-2 py-1" />
          </label>
          <label class="flex items-center gap-2 text-sm">{{ tr('Daily quota — teachers') }}
            <input v-model.number="aiSettings.dailyQuotaTeacher" type="number" min="0"
                   class="w-20 border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded px-2 py-1" />
          </label>
          <button @click="saveAiSettings" :disabled="aiSaving"
                  class="bg-amber-500 hover:bg-amber-400 text-slate-900 rounded-lg px-4 py-1.5 text-sm font-medium disabled:opacity-50">
            {{ aiSaving ? tr('Saving…') : tr('Save') }}
          </button>
        </template>

        <div class="border-t border-slate-200 dark:border-slate-800 pt-3 mt-4">
          <h3 class="font-semibold text-sm mb-1">{{ tr('AI provider (bring your own key)') }}</h3>
          <p class="text-xs text-slate-500 dark:text-slate-400 mb-2">
            {{ tr('Leave everything blank to keep using the platform default.') }}
          </p>
          <template v-if="aiProvider">
            <label class="flex flex-col gap-1 text-sm mb-2">
              <span class="text-xs text-slate-500 dark:text-slate-400">
                {{ tr('API key') }} {{ aiProvider.hasApiKey ? tr('(saved: {p}) ', { p: aiProvider.apiKeyPreview }).trim() : tr('(none — using the platform default)') }}
              </span>
              <div class="flex gap-2">
                <input v-model="aiProviderForm.apiKey" type="password" :placeholder="tr('Leave blank to keep the saved key')" :aria-label="tr('Leave blank to keep the saved key')"
                       class="flex-1 border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5" />
                <button v-if="aiProvider.hasApiKey" @click="clearAiProviderKey" class="row-action-btn row-action-btn--danger shrink-0">{{ tr('Clear') }}</button>
              </div>
            </label>
            <label for="ai-base-url" class="block text-xs text-slate-500 dark:text-slate-400 mt-2">{{ tr('Base URL') }}</label>
            <input id="ai-base-url" v-model="aiProviderForm.baseUrl" :placeholder="tr('Base URL (blank = platform default)')" :aria-label="tr('Base URL (blank = platform default)')"
                   class="w-full mb-2 border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5 text-sm" />
            <label for="ai-model" class="block text-xs text-slate-500 dark:text-slate-400 mt-2">{{ tr('Model') }}</label>
            <input id="ai-model" v-model="aiProviderForm.model" :placeholder="tr('Model (blank = platform default)')" :aria-label="tr('Model (blank = platform default)')"
                   class="w-full mb-2 border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5 text-sm" />
            <label for="ai-generate-model" class="block text-xs text-slate-500 dark:text-slate-400 mt-2">{{ tr('Model for generating problems') }}</label>
            <input id="ai-generate-model" v-model="aiProviderForm.generateModel" :placeholder="tr('Generate-problem model (blank = same as above)')" :aria-label="tr('Generate-problem model (blank = same as above)')"
                   class="w-full mb-2 border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5 text-sm" />
            <p v-if="aiProviderMsg" class="text-xs text-emerald-600 dark:text-emerald-400 mb-2">{{ aiProviderMsg }}</p>
            <button @click="saveAiProvider" :disabled="aiProviderSaving"
                    class="bg-amber-500 hover:bg-amber-400 text-slate-900 rounded-lg px-4 py-1.5 text-sm font-medium disabled:opacity-50">
              {{ aiProviderSaving ? tr('Saving…') : tr('Save') }}
            </button>
          </template>
        </div>
        <div v-if="aiExtras" class="border-t border-slate-200 dark:border-slate-800 pt-3 mt-4">
          <h3 class="font-semibold text-sm mb-1">{{ tr('Tuning and backup providers') }}</h3>
          <p class="text-xs text-slate-500 dark:text-slate-400 mb-3">
            {{ tr('Used only while this organization has its own API key above — the platform\'s settings and backups never apply to you, and yours never apply to anyone else. Backups are tried in order when your provider fails (timeout, 429, 5xx, 401/403, empty reply; not for a 400/422). A backup with a blank key or URL uses the same account and address as your main provider. Backup URLs must be public https addresses.') }}
          </p>
          <div class="grid sm:grid-cols-2 gap-2 text-sm max-w-md mb-3">
            <label class="flex flex-col gap-1">
              <span class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Max tokens per hint (100–16000)') }}</span>
              <input v-model="aiExtrasForm.maxTokens" type="number" min="100" max="16000" :placeholder="tr('default')" :aria-label="tr('default')"
                     class="border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5" />
            </label>
            <label class="flex flex-col gap-1">
              <span class="text-xs text-slate-500 dark:text-slate-400">{{ tr('Reasoning effort (only if your model supports it)') }}</span>
              <select v-model="aiExtrasForm.reasoningEffort"
                      class="border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5" :aria-label="tr('default / don\'t send')">
                <option value="">{{ tr('default / don\'t send') }}</option>
                <option value="low">{{ tr('low') }}</option><option value="medium">{{ tr('medium') }}</option><option value="high">{{ tr('high') }}</option>
              </select>
            </label>
          </div>
          <div v-for="(f, i) in aiExtrasForm.fallbacks" :key="f.id || 'new' + i" class="border border-slate-200 dark:border-slate-800 rounded-lg p-3 mb-2 max-w-md space-y-2 text-sm">
            <div class="flex items-center gap-2">
              <span class="text-xs font-semibold text-slate-500 dark:text-slate-400">{{ tr('Backup {n}', { n: i + 1 }) }}</span>
              <button @click="aiExtrasForm.fallbacks.splice(i, 1)" class="row-action-btn row-action-btn--danger ml-auto">{{ tr('Remove') }}</button>
            </div>
            <input v-model="f.model" :placeholder="tr('Model')" :aria-label="tr('Model')"
                   class="w-full border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5" />
            <input :aria-label="f.keyPreview ? tr('API key (saved: {p}) — blank keeps it', { p: f.keyPreview }) : tr('API key (blank = same as the main provider)')" v-model="f.apiKey" type="password" :placeholder="f.keyPreview ? tr('API key (saved: {p}) — blank keeps it', { p: f.keyPreview }) : tr('API key (blank = same as the main provider)')"
                   class="w-full border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5" />
            <input v-model="f.baseUrl" :placeholder="tr('Base URL (blank = same as the main provider)')" :aria-label="tr('Base URL (blank = same as the main provider)')"
                   class="w-full border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5" />
          </div>
          <button v-if="aiExtrasForm.fallbacks.length < 5" @click="addAiFallback" class="row-action-btn row-action-btn--accent">{{ tr('+ Add backup provider') }}</button>
          <p v-if="aiExtrasMsg" class="text-xs text-emerald-600 dark:text-emerald-400 mt-2">{{ aiExtrasMsg }}</p>
          <div>
            <button @click="saveAiExtras" :disabled="aiExtrasSaving"
                    class="mt-3 bg-amber-500 hover:bg-amber-400 text-slate-900 rounded-lg px-4 py-1.5 text-sm font-medium disabled:opacity-50">
              {{ aiExtrasSaving ? tr('Saving…') : tr('Save') }}
            </button>
          </div>
        </div>
      </section>

      <!-- LTI: this org's own platform registrations only -->
      <section v-show="tab === 'lti'" class="space-y-5">
        <div class="border border-slate-200 dark:border-slate-800 rounded-xl p-4">
          <h2 class="font-semibold text-sm mb-1">{{ tr('Tool configuration') }}</h2>
          <p class="text-xs text-slate-500 dark:text-slate-400 mb-3">
            {{ tr('Give these to whoever registers BeeCoding as an external tool in your LMS. The LMS gives back an issuer, a client ID, and its own login/token/JWKS URLs — register the platform below with those.') }}
          </p>
          <div v-if="ltiToolConfig" class="space-y-1.5 text-xs">
            <div v-for="[label, value] in [
              ['OIDC login initiation URL', ltiToolConfig.loginInitiationUrl],
              ['Launch / redirect URL', ltiToolConfig.launchUrl],
              ['Public JWKS URL', ltiToolConfig.jwksUrl],
              ['Deep Linking URL', ltiToolConfig.deepLinkingUrl],
            ]" :key="label" class="flex items-center gap-2">
              <span class="w-40 shrink-0 text-slate-500 dark:text-slate-400">{{ label }}</span>
              <code class="flex-1 min-w-0 truncate bg-slate-100 dark:bg-slate-800 rounded px-2 py-1">{{ value }}</code>
              <button @click="copyLtiValue(value)" class="shrink-0 text-slate-500 dark:text-slate-400 hover:text-slate-700 dark:hover:text-slate-200" :title="tr('Copy')">⧉</button>
            </div>
            <p v-if="ltiCopyMsg" class="text-emerald-600 dark:text-emerald-400">{{ ltiCopyMsg }}</p>
          </div>
        </div>

        <div>
          <div class="flex items-center gap-2 mb-2">
            <h2 class="font-semibold text-sm">{{ tr('Registered platforms') }}</h2>
            <button @click="startNewLtiPlatform" class="ml-auto text-xs bg-amber-500 text-slate-900 rounded-lg px-3 py-1 font-medium">{{ tr('+ Add platform') }}</button>
          </div>

          <div v-if="ltiEditing" class="border border-slate-200 dark:border-slate-800 rounded-xl p-4 mb-3 space-y-2 text-sm">
            <h3 class="font-semibold text-xs text-slate-500 dark:text-slate-400">{{ ltiEditing === 'new' ? tr('New platform') : tr('Edit platform') }}</h3>
            <input v-model="ltiForm.name" :placeholder="tr('Name (e.g. Moodle)')" :aria-label="tr('Name')" class="w-full border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5" />
            <input v-model="ltiForm.issuer" :placeholder="tr('Issuer (iss)')" :aria-label="tr('Issuer (iss)')" class="w-full border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5" />
            <input v-model="ltiForm.clientId" :placeholder="tr('Client ID')" :aria-label="tr('Client ID')" class="w-full border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5" />
            <input v-model="ltiForm.deploymentIds" :placeholder="tr('Deployment ID(s), comma-separated')" :aria-label="tr('Deployment ID(s), comma-separated')" class="w-full border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5" />
            <input v-model="ltiForm.authLoginUrl" :placeholder="tr('Auth login URL')" :aria-label="tr('Auth login URL')" class="w-full border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5" />
            <input v-model="ltiForm.authTokenUrl" :placeholder="tr('Auth token URL')" :aria-label="tr('Auth token URL')" class="w-full border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5" />
            <input v-model="ltiForm.jwksUrl" :placeholder="tr('JWKS (key set) URL')" :aria-label="tr('JWKS (key set) URL')" class="w-full border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-3 py-1.5" />
            <p class="text-[11px] text-slate-500 dark:text-slate-400">
              {{ tr('Launches through this platform auto-join this organization and auto-assign new boards to it.') }}
            </p>
            <label class="flex items-center gap-2 text-xs"><input type="checkbox" v-model="ltiForm.enabled" /> {{ tr('Enabled') }}</label>
            <div class="flex gap-2 pt-1">
              <button @click="saveLtiPlatform" class="bg-amber-500 text-slate-900 rounded-lg px-4 py-1.5 text-sm font-medium">{{ tr('Save') }}</button>
              <button @click="cancelLtiEdit" class="text-slate-500 dark:text-slate-400 px-3 text-sm">{{ tr('Cancel') }}</button>
            </div>
          </div>

          <!-- mobile: cards -->
          <div v-if="tableView === 'card'" class="space-y-2">
            <div v-for="p in ltiPlatforms" :key="p.id" class="border border-slate-200 dark:border-slate-800 rounded-xl p-3">
              <div class="flex items-start justify-between gap-2">
                <div class="font-medium text-sm">{{ p.name }}</div>
                <span class="text-[11px] px-1.5 py-0.5 rounded-full whitespace-nowrap shrink-0"
                      :class="p.enabled ? 'bg-emerald-100 text-emerald-700 dark:bg-emerald-500/15 dark:text-emerald-300' : 'bg-slate-200 text-slate-700 dark:bg-slate-700 dark:text-slate-300'">
                  {{ p.enabled ? tr('enabled') : tr('disabled') }}
                </span>
              </div>
              <div class="text-[11px] text-slate-500 dark:text-slate-400 truncate mt-1">{{ p.issuer }}</div>
              <div class="text-[11px] text-slate-500 dark:text-slate-400 truncate">{{ p.clientId }}</div>
              <div class="mt-2 flex gap-3">
                <button @click="startEditLtiPlatform(p)" class="row-action-btn row-action-btn--accent">{{ tr('Edit') }}</button>
                <button @click="deleteLtiPlatform(p)" class="row-action-btn row-action-btn--danger">{{ tr('Remove') }}</button>
              </div>
            </div>
            <p v-if="ltiPlatforms && !ltiPlatforms.length" class="text-slate-500 dark:text-slate-400 text-sm">{{ tr('No platforms registered yet.') }}</p>
          </div>

          <!-- desktop: table -->
          <div v-if="tableView === 'table'" class="overflow-x-auto">
            <table class="w-full text-sm">
              <thead>
                <tr class="text-xs text-left text-slate-500 dark:text-slate-400 border-b border-slate-200 dark:border-slate-800">
                  <th class="font-normal py-1.5 pr-3">{{ tr('Name') }}</th><th class="font-normal pr-3">{{ tr('Issuer') }}</th>
                  <th class="font-normal pr-3">{{ tr('Client ID') }}</th>
                  <th class="font-normal pr-3">{{ tr('Status') }}</th><th class="font-normal pr-3"></th>
                </tr>
              </thead>
              <tbody class="[&_td]:py-1.5 [&_td]:pr-3">
                <tr v-for="p in ltiPlatforms" :key="p.id" class="border-b border-slate-100 dark:border-slate-800/60">
                  <td class="font-medium">{{ p.name }}</td>
                  <td class="text-[11px] text-slate-500 dark:text-slate-400 max-w-40 truncate">{{ p.issuer }}</td>
                  <td class="text-[11px] text-slate-500 dark:text-slate-400 max-w-32 truncate">{{ p.clientId }}</td>
                  <td>
                    <span class="text-[11px] px-1.5 py-0.5 rounded-full whitespace-nowrap"
                          :class="p.enabled ? 'bg-emerald-100 text-emerald-700 dark:bg-emerald-500/15 dark:text-emerald-300' : 'bg-slate-200 text-slate-700 dark:bg-slate-700 dark:text-slate-300'">
                      {{ p.enabled ? tr('enabled') : tr('disabled') }}
                    </span>
                  </td>
                  <td class="whitespace-nowrap">
                    <button @click="startEditLtiPlatform(p)" class="row-action-btn row-action-btn--accent mr-1">{{ tr('Edit') }}</button>
                    <button @click="deleteLtiPlatform(p)" class="row-action-btn row-action-btn--danger">{{ tr('Remove') }}</button>
                  </td>
                </tr>
                <tr v-if="ltiPlatforms && !ltiPlatforms.length"><td colspan="5" class="text-slate-500 dark:text-slate-400 py-3">{{ tr('No platforms registered yet.') }}</td></tr>
              </tbody>
            </table>
          </div>
        </div>
      </section>
    </template>
  </div>
</template>
