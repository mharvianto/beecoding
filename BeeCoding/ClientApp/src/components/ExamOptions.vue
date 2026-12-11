<script setup>
import { tr } from '../lib/i18n';

// The three exam switches, independent of each other, and the networks the exam is expected to be taken from: on a problem group, or on the board for ungrouped problems.
const props = defineProps({ modelValue: { type: Object, required: true } });   // { examMode, blockPaste, noAiHints, allowedIps }
const emit = defineEmits(['update:modelValue']);
const OPTIONS = [
  ['examMode', 'Hide other students’ work'],
  ['blockPaste', 'Block paste in the editor'],
  ['noAiHints', 'Switch off AI hints'],
];
const set = (key, on) => emit('update:modelValue', { ...props.modelValue, [key]: on });
</script>

<template>
  <div class="space-y-1.5">
    <label v-for="[key, label] in OPTIONS" :key="key" class="flex items-center gap-2 text-sm">
      <input type="checkbox" :checked="!!modelValue[key]" @change="set(key, $event.target.checked)" />
      {{ tr(label) }}
    </label>
    <label class="block text-sm pt-1">
      <span class="text-slate-600 dark:text-slate-300">{{ tr('Expected networks (optional)') }}</span>
      <input :value="modelValue.allowedIps || ''" @change="set('allowedIps', $event.target.value)" maxlength="300" placeholder="10.0.0.0/24, 203.0.113.7"
             class="mt-1 w-full border border-slate-400 dark:border-slate-500 dark:bg-slate-800 rounded-lg px-2 py-1 text-sm font-mono" />
      <span class="block text-[11px] text-slate-500 dark:text-slate-400 mt-0.5">{{ tr('Addresses students use in an exam problem are kept for a while. Someone working from elsewhere is marked in the Grid for you to look at; they are never blocked.') }}</span>
    </label>
  </div>
</template>
