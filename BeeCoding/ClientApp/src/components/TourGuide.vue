<script setup>
import { tr } from '../lib/i18n';
import { ref, computed, watch, onBeforeUnmount } from 'vue';
import { useRoute } from 'vue-router';
import { useAuth } from '../stores/auth';
import { TOURS, tourFor, tourState, tourReplay, markTourSeen, declineTours, visibleTarget, startTour } from '../lib/tour';

// Offers the tour once (a small card, nothing is blocked); after a yes, each other page with a tour shows its own the first time.
const auth = useAuth();
const route = useRoute();
// not on top of the guided first problem, which has its own card
const id = computed(() => (auth.user && !auth.mustSetupMfa && !auth.mustVerify && route.query.guide !== 'first' ? tourFor(route.path, auth.isTeacher) : null));
const offer = ref(false);
let running = null;
let timer = null;
let run = 0;   // a newer page (or leaving) makes older waits and loads give up

function stop() {
  run++;
  clearInterval(timer);
  offer.value = false;
  running?.destroy();
  running = null;
}

async function show(tour) {
  stop();
  const mine = run;
  markTourSeen(tour);
  try {
    const d = await startTour(tour);
    if (mine === run) running = d; else d?.destroy();
  } catch { /* the library did not load: the page works without a tour */ }
}

// The page loads its data first: wait (up to 10 s) until the tour's first target is on the screen.
function whenReady(tour, then) {
  stop();
  let tries = 50;
  timer = setInterval(() => {
    if (visibleTarget(TOURS[tour][0][0])) { clearInterval(timer); then(); }
    else if (--tries <= 0) clearInterval(timer);
  }, 200);
}

watch([id, () => route.path], ([tour]) => {
  stop();
  if (!tour) return;
  const state = tourState(tour);
  if (state !== 'no') whenReady(tour, () => (state === 'ask' ? (offer.value = true) : show(tour)));
}, { immediate: true });
watch(tourReplay, () => { if (id.value) show(id.value); });
onBeforeUnmount(stop);

function decline() { declineTours(); offer.value = false; }
</script>

<template>
  <div v-if="offer" role="region" :aria-label="tr('Page tour')"
       class="fixed z-30 right-4 bottom-4 max-w-xs rounded-xl border border-amber-300 dark:border-amber-500/40 bg-white dark:bg-slate-900 shadow-lg p-4 text-sm">
    <p class="font-semibold mb-1">{{ tr('New here?') }}</p>
    <p class="text-slate-600 dark:text-slate-300 mb-3">{{ tr('A short tour shows where things are on this page.') }}</p>
    <div class="flex gap-2 justify-end">
      <button type="button" @click="decline" class="row-action-btn">{{ tr('No thanks') }}</button>
      <button type="button" @click="show(id)" class="bg-amber-500 hover:bg-amber-400 text-slate-900 font-medium rounded-lg px-3 py-1.5">{{ tr('Start tour') }}</button>
    </div>
  </div>
</template>
