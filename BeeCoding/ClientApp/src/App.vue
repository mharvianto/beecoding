<script setup>
import { tr } from './lib/i18n';
import LogoMark from './components/LogoMark.vue';
import { ref, watch, computed, onMounted, onBeforeUnmount } from 'vue';
import { useRouter, useRoute } from 'vue-router';
import { useAuth } from './stores/auth';
import { useProgress } from './stores/progress';
import AppFooter from './components/AppFooter.vue';
import UndoToast from './components/UndoToast.vue';
import ConfirmDialog from './components/ConfirmDialog.vue';
import CelebrationToast from './components/CelebrationToast.vue';
import BadgeToast from './components/BadgeToast.vue';
import { useBadgeToast } from './stores/badgeToast';
import NotificationBell from './components/NotificationBell.vue';
import UserMenu from './components/UserMenu.vue';
import TourGuide from './components/TourGuide.vue';
import DocLangToggle from './components/DocLangToggle.vue';
import VerifyEmailBanner from './components/VerifyEmailBanner.vue';
import MfaOfferBanner from './components/MfaOfferBanner.vue';
import OrgInviteBanner from './components/OrgInviteBanner.vue';
import NotificationOfferBanner from './components/NotificationOfferBanner.vue';
import SurveyOfferBanner from './components/SurveyOfferBanner.vue';
import MfaRequiredBanner from './components/MfaRequiredBanner.vue';
import { onSignedIn, onSignedOut } from './lib/prefs';
import NotificationToast from './components/NotificationToast.vue';
import { useNotifications, notificationTarget } from './stores/notifications';
import { refreshPush } from './lib/browserNotify';
import { api } from './lib/api';
import { useUndoToast } from './stores/undoToast';
import { celebrate } from './lib/confetti';
import { playgroundFocus } from './lib/playgroundFocus';

const auth = useAuth();
const progress = useProgress();
const notifications = useNotifications();
const undoToast = useUndoToast();
const router = useRouter();
const route = useRoute();
// The two-step-verification nudge stays out of the way while someone is solving a problem or using the playground.
const quietRoute = computed(() => /\/problems\/[^/]+$/.test(route.path) || route.path.startsWith('/practice/') || route.path.startsWith('/playground'));

const mobileNavOpen = ref(false);
watch(() => route.path, () => { mobileNavOpen.value = false; });

// The footer flows at the end of the page content (not pinned). Skip it on the
// full-height editor views where there is no natural page bottom. Problem/practice
// ids are slugs now, not numbers — match any slug but exclude the "new" segment,
// which is the ordinary (footer-having) create-problem form.
const showFooter = computed(() =>
  !/^\/boards\/[^/]+\/problems\/(?!new$)[^/]+$/.test(route.path) && !/^\/practice\/[^/]+$/.test(route.path)
  && !/^\/boards\/[^/]+\/live$/.test(route.path) && route.path !== '/playground');

// Scratch-editor pages that offer a "Full screen" toggle hiding the navbar (see
// lib/playgroundFocus.js) — honoured only here so it can't strand the navbar elsewhere.
const focusRoute = computed(() => route.path === '/playground' || /^\/boards\/[^/]+\/live$/.test(route.path));

// keep the header XP in sync with who's logged in
// (accounts held on the 2-step setup screen can't call the API yet, so nothing is loaded for them)
// Keep display preferences in step with the account (lib/prefs.js): pull on sign-in, stop mirroring on sign-out.
watch(() => auth.user?.id, (id) => (id ? onSignedIn(id) : onSignedOut()), { immediate: true });

const activeUserId = computed(() => (auth.mustSetupMfa ? null : auth.user?.id));
watch(activeUserId, (id) => (id ? progress.refresh() : progress.reset()), { immediate: true });
// A new badge is announced once: after XP changes (a solve), ask the server what was earned since the last look. The first value after sign-in is only the baseline.
const badgeToast = useBadgeToast();
let xpBaseline = null;
watch(activeUserId, () => { xpBaseline = null; });
watch(() => (progress.ready ? progress.xp : null), async (xp) => {
  if (xp === null) return;
  if (xpBaseline === null) { xpBaseline = xp; return; }
  if (xp === xpBaseline) return;
  xpBaseline = xp;
  try { const fresh = await api.get('/api/me/badges/new'); if (fresh.length) badgeToast.show(fresh); } catch { /* a toast is optional */ }
});
// The Journey link shows only while a journey is published (admins always see it, to build one). Re-checked when entering/leaving /journey pages.
const journeyOpen = ref(false);
const journeyOff = ref(false);   // the admin switched the feature off
watch([activeUserId, () => route.path.startsWith('/journey')], async ([id]) => {
  try { const st = id ? await api.get('/api/journeys/status') : { enabled: true, open: false }; journeyOff.value = !st.enabled; journeyOpen.value = st.open; } catch { journeyOpen.value = false; }
}, { immediate: true });

// Bell + live toasts for reactions/comments on my wall posts. No toast when the user is
// already on the board it's about — the card itself shows the new feedback there.
notifications.suppressToast = (n) => route.path === `/boards/${n.boardSlug}`;
notifications.onBrowserClick = (n) => { notifications.markRead(n); router.push(notificationTarget(n)); };
// The teacher removed this user from a board: if they're inside it, send them back to the list.
notifications.onMemberRemoved = (e) => {
  if (route.path === `/boards/${e.boardSlug}` || route.path.startsWith(`/boards/${e.boardSlug}/`)) router.push('/boards');
  undoToast.show(tr(e.left ? 'You left “{p0}”.' : 'You were removed from “{p0}”.', { p0: e.boardTitle }));
};
watch(activeUserId, (id) => { if (id) { notifications.start(); refreshPush(api); } else notifications.stop(); }, { immediate: true });
// A notification clicked while the app is open in another tab: the service worker asks us to route there.
navigator.serviceWorker?.addEventListener('message', (e) => { if (e.data?.type === 'navigate' && typeof e.data.url === 'string') router.push(e.data.url); });

// Celebrate a level-up anywhere in the app. `levelBaseline` is the level as of the
// last hydration; null while logged out — so a fresh login that loads level 5 does
// not fire, only an actual increase afterwards.
let levelBaseline = null;
watch(
  () => [progress.ready, progress.level],
  ([ready, lvl]) => {
    if (!ready) { levelBaseline = null; return; }
    if (levelBaseline == null) { levelBaseline = lvl; return; }
    if (lvl > levelBaseline) celebrate({ count: 260, duration: 3800, waves: 5, force: true });
    levelBaseline = lvl;
  },
);

async function logout() {
  await auth.logout();
  progress.reset();
  router.push('/login');
}

// On mobile the soft keyboard overlays the page without shrinking the layout
// viewport, so it hides the editor / toolbar. Track the *visual* viewport and
// expose it as --app-h; the root uses it as its height (see style.css).
function syncViewportHeight() {
  const vv = window.visualViewport;
  // vv.height shrinks under pinch-zoom (innerHeight / scale); scaling it back keeps the app at
  // full height there, while a keyboard (scale stays 1) still shrinks it.
  const h = vv ? vv.height * vv.scale : window.innerHeight;
  document.documentElement.style.setProperty('--app-h', h + 'px');
}
// The server answered 403 "mfa_required": the platform's two-step policy began to apply to this account mid-session (admin promoted
// them, or switched the policy on). Without this the page keeps its old copy of the user and every list just fails silently.
async function onMfaRequired() {
  if (auth.mustSetupMfa) return;
  await auth.fetchMe();
  if (auth.mustSetupMfa) router.push('/account/security');
}
onMounted(() => {
  window.addEventListener('beecoding:mfa-required', onMfaRequired);
  syncViewportHeight();
  window.visualViewport?.addEventListener('resize', syncViewportHeight);
  window.visualViewport?.addEventListener('scroll', syncViewportHeight);
  window.addEventListener('resize', syncViewportHeight);
  window.addEventListener('orientationchange', syncViewportHeight);
});
onBeforeUnmount(() => {
  window.removeEventListener('beecoding:mfa-required', onMfaRequired);
  window.visualViewport?.removeEventListener('resize', syncViewportHeight);
  window.visualViewport?.removeEventListener('scroll', syncViewportHeight);
  window.removeEventListener('resize', syncViewportHeight);
  window.removeEventListener('orientationchange', syncViewportHeight);
});
</script>

<template>
  <div class="h-full min-h-0 flex flex-col">
    <a href="#main" @click.prevent="$el.querySelector('#main')?.focus()"
       class="sr-only focus:not-sr-only focus:absolute focus:z-[60] focus:m-2 focus:px-3 focus:py-2 focus:rounded-lg focus:bg-amber-500 focus:text-white">{{ tr('Skip to content') }}</a>
    <header v-if="auth.user && !(playgroundFocus && focusRoute)" class="shrink-0 bg-white dark:bg-slate-900 border-b border-slate-200 dark:border-slate-800">
      <div class="max-w-7xl mx-auto px-4 py-2 flex items-center gap-x-4 gap-y-2 flex-wrap">
        <button @click="mobileNavOpen = !mobileNavOpen"
                class="order-1 md:hidden shrink-0 p-1 -ml-1 text-slate-500 dark:text-slate-400" :aria-label="tr('Menu')">
          <svg v-if="!mobileNavOpen" viewBox="0 0 24 24" class="w-5 h-5" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round">
            <path d="M4 6h16M4 12h16M4 18h16" />
          </svg>
          <svg v-else viewBox="0 0 24 24" class="w-5 h-5" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round">
            <path d="M6 6l12 12M18 6L6 18" />
          </svg>
        </button>

        <RouterLink to="/boards" class="order-2 font-bold text-lg text-amber-700 dark:text-amber-400 shrink-0"><LogoMark />BeeCoding</RouterLink>

        <!-- primary nav: burger-toggled dropdown on mobile, inline row after the logo on ≥md -->
        <nav :aria-label="tr('Main')" :class="mobileNavOpen ? 'flex' : 'hidden'"
             class="md:flex order-5 md:order-2 w-full md:w-auto flex-col md:flex-row items-start md:items-center gap-3 md:gap-4 text-sm
                    text-slate-500 dark:text-slate-400 [&_a:hover]:text-slate-900 dark:[&_a:hover]:text-slate-100
                    border-t md:border-0 border-slate-200 dark:border-slate-800 pt-3 md:pt-0 mt-1 md:mt-0">
          <RouterLink to="/boards" @click="mobileNavOpen = false">{{ tr('Boards') }}</RouterLink>
          <RouterLink to="/practice" data-tour="nav-practice" @click="mobileNavOpen = false">{{ tr('Practice') }}</RouterLink>
          <RouterLink v-if="journeyOpen || (auth.user?.isAdmin && !journeyOff)" to="/journey" @click="mobileNavOpen = false">{{ tr('Journey') }}</RouterLink>
          <RouterLink to="/playground" @click="mobileNavOpen = false">{{ tr('Playground') }}</RouterLink>
          <RouterLink to="/leaderboard" @click="mobileNavOpen = false">{{ tr('Leaderboard') }}</RouterLink>
          <RouterLink to="/bank" data-tour="nav-bank" @click="mobileNavOpen = false">{{ auth.isTeacher ? tr('Problem bank') : tr('My problems') }}</RouterLink>
        </nav>

        <div class="order-3 ml-auto flex items-center gap-2 sm:gap-3 text-sm shrink-0">
          <RouterLink to="/leaderboard" v-if="progress.ready"
                      class="hidden md:flex items-center gap-2" :title="tr('Your XP: {xp} · {next} XP to Lv {lv}', { xp: progress.xp, next: progress.toNext, lv: progress.level + 1 })">
            <span class="text-xs font-semibold text-amber-700 dark:text-amber-400">Lv {{ progress.level }}</span>
            <span class="hidden xl:block w-16 h-1.5 rounded-full bg-slate-200 dark:bg-slate-700 overflow-hidden">
              <span class="block h-full bg-amber-400" :style="{ width: (progress.pct * 100) + '%' }"></span>
            </span>
            <span class="hidden xl:inline text-xs text-slate-500 dark:text-slate-400">{{ tr('{xp} XP · {next} to Lv {lv}', { xp: progress.xp, next: progress.toNext, lv: progress.level + 1 }) }}</span>
          </RouterLink>
          <DocLangToggle class="hidden sm:inline-flex" />
          <NotificationBell />
          <UserMenu @logout="logout" />
        </div>
      </div>
    </header>
    <MfaRequiredBanner v-if="auth.mustSetupMfa || auth.adminHeld" />
    <VerifyEmailBanner v-else-if="auth.user && auth.needsVerification && !auth.mustVerify && route.path !== '/verify-email'" />
    <OrgInviteBanner v-else-if="auth.user?.pendingOrgInvites > 0 && !route.path.startsWith('/account/profile')" />
    <MfaOfferBanner v-else-if="auth.user && auth.user.mfaEnabled === false && !auth.user.mfaOfferSnoozed && !route.path.startsWith('/account/security') && !quietRoute" />
    <!-- one nudge at a time: this one waits until the two-step offer is answered or not applicable -->
    <NotificationOfferBanner v-else-if="auth.user && !route.path.startsWith('/account')" />
    <!-- waits for the two-step offer, like the notification one: one nudge at a time -->
    <SurveyOfferBanner v-if="auth.user && (auth.user.mfaEnabled !== false || auth.user.mfaOfferSnoozed) && !auth.mustSetupMfa && !auth.needsVerification && !quietRoute && !route.path.startsWith('/survey') && !route.path.startsWith('/account')" />
    <main id="main" tabindex="-1" class="flex-1 min-h-0 flex flex-col outline-none">
      <div class="flex-1 min-h-0 overflow-y-auto flex flex-col">
        <div class="flex-1" :class="{ 'min-h-0': !showFooter }">
          <RouterView v-slot="{ Component, route: r }">
            <component :is="Component" :key="r.meta.keyed ? r.path : undefined" />
          </RouterView>
        </div>
        <AppFooter v-if="showFooter" class="shrink-0" />
      </div>
    </main>
    <TourGuide v-if="auth.user" />
    <UndoToast />
    <ConfirmDialog />
    <CelebrationToast />
    <BadgeToast v-if="auth.user" />
    <NotificationToast v-if="auth.user" />
  </div>
</template>
