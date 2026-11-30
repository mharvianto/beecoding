<script setup>
import { tr } from '../lib/i18n';
import { ref, computed, watch } from 'vue';
import Icon from './Icon.vue';
import { EXAMPLE, stepsNow, hintFor } from '../lib/firstProblem';

// A checklist beside the problem (not an overlay: the student has to type and press the buttons while reading it).
const props = defineProps({ language: { type: String, default: 'c' }, code: { type: String, default: '' }, runOut: { type: Object, default: null }, submissions: { type: Array, required: true } });
const emit = defineEmits(['close']);

const TITLES = ['Type the print line inside main', 'Press Run', 'Read the output: it should say Halo Dunia', 'Press Submit', 'See the result: Accepted'];
// a step once done stays done, though the next Run clears the old output
const done = ref([false, false, false, false, false]);
watch(() => stepsNow(props), (now) => { done.value = done.value.map((d, i) => d || now[i]); }, { immediate: true });
const current = computed(() => done.value.indexOf(false));

const last = ref(null);
watch(() => props.runOut, (r) => { if (r) last.value = 'run'; });
watch(() => `${props.submissions[0]?.id}:${props.submissions[0]?.status}`, () => { if (props.submissions[0]) last.value = 'submit'; });
const hint = computed(() => (current.value === -1 ? null : hintFor(last.value, props)));

const copied = ref(false);
async function copy() {
  try { await navigator.clipboard.writeText(EXAMPLE[props.language]); copied.value = true; setTimeout(() => { copied.value = false; }, 1500); }
  catch { /* no permission or an insecure page: the line can be typed */ }
}
</script>

<template>
  <section :aria-label="tr('Your first program')" class="mb-3 rounded-xl border border-amber-300 dark:border-amber-500/40 bg-amber-50 dark:bg-amber-500/10 p-3 text-sm">
    <div class="flex items-start gap-2">
      <h2 class="font-semibold flex-1">{{ tr('Your first program') }}</h2>
      <button type="button" @click="emit('close')" :aria-label="tr('Close the guide')" :title="tr('Close the guide')" class="text-slate-500 dark:text-slate-400 px-1">✕</button>
    </div>
    <ol class="mt-2 space-y-1.5">
      <li v-for="(t, i) in TITLES" :key="t" :data-done="done[i]" :aria-current="current === i ? 'step' : undefined" class="flex gap-2">
        <span class="w-5 shrink-0 text-center font-semibold" :class="done[i] ? 'text-emerald-700 dark:text-emerald-300' : 'text-slate-500 dark:text-slate-400'">
          <template v-if="done[i]">✓<span class="sr-only">{{ tr('done') }}</span></template><template v-else>{{ i + 1 }}</template>
        </span>
        <div class="flex-1 min-w-0" :class="done[i] ? 'text-slate-500 dark:text-slate-400' : current === i ? 'font-semibold' : ''">
          {{ tr(t) }}
          <span v-if="i === 3 && current === 3" class="block text-xs font-normal text-slate-600 dark:text-slate-300">{{ tr('Wait a moment after Run before pressing Submit.') }}</span>
          <div v-if="i === 0 && current === 0" class="mt-1 flex items-center gap-2 flex-wrap font-normal">
            <code class="rounded bg-slate-900 text-slate-100 px-2 py-1 text-xs">{{ EXAMPLE[language] }}</code>
            <button type="button" @click="copy" class="row-action-btn"><Icon name="copy" /> {{ copied ? tr('Copied') : tr('Copy') }}</button>
            <span class="basis-full text-xs text-slate-600 dark:text-slate-300">{{ tr('Put it on the empty line above return 0;') }}</span>
          </div>
        </div>
      </li>
    </ol>
    <p role="status" class="mt-2 text-rose-700 dark:text-rose-300" :class="{ hidden: !hint }">{{ hint ? tr(hint) : '' }}</p>
    <p v-if="current === -1" class="mt-2">
      {{ tr('Well done, you solved your first problem!') }}
      <RouterLink to="/practice" class="font-semibold underline">{{ tr('Pick your next problem') }}</RouterLink>
    </p>
  </section>
</template>
