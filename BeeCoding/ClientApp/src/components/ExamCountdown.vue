<script setup>
import { ref, computed, onMounted, onBeforeUnmount } from 'vue';
import { tr } from '../lib/i18n';
import Icon from './Icon.vue';
import { parseUtc, secondsLeft, formatLeft, levelFor } from '../lib/countdown';

// Time left until the group closes. Counts against the server's clock (see lib/countdown.js); tells the page when it reaches zero.
const props = defineProps({ closesAt: { type: String, required: true }, serverNow: { type: String, default: null } });
const emit = defineEmits(['closed']);

const offsetMs = props.serverNow ? parseUtc(props.serverNow) - Date.now() : 0;
const left = ref(secondsLeft(props.closesAt, offsetMs));
const level = computed(() => levelFor(left.value));
// A screen reader hears the level change, not every second.
const spoken = computed(() => ({
  soon: tr('Less than 10 minutes left in this session.'), urgent: tr('Less than 1 minute left in this session.'), calm: '', over: '',
})[level.value]);
let timer;
onMounted(() => {
  timer = setInterval(() => {
    left.value = secondsLeft(props.closesAt, offsetMs);
    if (left.value <= 0) { clearInterval(timer); emit('closed'); }
  }, 1000);
  if (left.value <= 0) emit('closed');
});
onBeforeUnmount(() => clearInterval(timer));
</script>

<template>
  <div v-if="left > 0" class="inline-flex items-center gap-1.5 mb-3 text-xs rounded-lg px-3 py-1.5 border font-medium tabular-nums"
       :class="{
         'bg-slate-50 dark:bg-slate-800 text-slate-600 dark:text-slate-300 border-slate-200 dark:border-slate-700': level === 'calm',
         'bg-amber-50 dark:bg-amber-500/10 text-amber-700 dark:text-amber-300 border-amber-200 dark:border-amber-500/30': level === 'soon',
         'bg-rose-50 dark:bg-rose-500/10 text-rose-700 dark:text-rose-300 border-rose-200 dark:border-rose-500/30': level === 'urgent',
       }">
    <Icon name="clock" aria-hidden="true" />
    <span>{{ tr('Closes in') }}</span>
    <span aria-hidden="true" class="font-mono">{{ formatLeft(left) }}</span>
    <span role="status" class="sr-only">{{ spoken }}</span>
  </div>
</template>
