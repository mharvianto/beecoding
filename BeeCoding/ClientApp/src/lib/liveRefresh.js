import { onMounted, onBeforeUnmount } from 'vue';

// A dashboard's own refresh: every minute while the browser tab is in front (and once on coming back after longer), never
// two at a time. `during` marks a load started by hand, so the timer does not run beside it.
export function useLiveRefresh(refresh, every = 60_000) {
  let busy = false;
  let timer = null;
  let last = Date.now();
  async function during(fn) {
    busy = true;
    try { await fn(); last = Date.now(); } finally { busy = false; }
  }
  const run = () => (busy || document.visibilityState !== 'visible' ? Promise.resolve() : during(refresh));
  const onVisible = () => { if (Date.now() - last >= every) run(); };
  onMounted(() => { timer = setInterval(run, every); document.addEventListener('visibilitychange', onVisible); });
  onBeforeUnmount(() => { clearInterval(timer); document.removeEventListener('visibilitychange', onVisible); });
  return { run, during };
}
