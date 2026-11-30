<script setup>
// "Today" beside the same hours a week ago, and today's busiest boards: the platform and the organization dashboards.
import { RouterLink } from 'vue-router';
import { tr } from '../lib/i18n';
import { todayTiles } from '../lib/adminAttention';

// linkBoards: only for someone who may open any of those boards (the platform admin, not an org admin).
defineProps({ today: { type: Object, default: null }, failed: Boolean, linkBoards: Boolean });
const clock = (d) => new Date(d.endsWith('Z') ? d : d + 'Z').toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
</script>

<template>
  <div class="space-y-5">
    <div v-if="today || failed">
      <h2 class="font-semibold text-sm mb-2">{{ tr('Today') }}</h2>
      <p v-if="failed" role="alert" class="text-sm text-rose-700 dark:text-rose-300">{{ tr('Today’s numbers could not be loaded.') }}</p>
      <dl v-else class="grid grid-cols-1 sm:grid-cols-3 gap-3">
        <div v-for="t in todayTiles(today)" :key="t.label" class="border border-slate-200 dark:border-slate-800 rounded-xl px-4 py-3">
          <dt class="text-xs text-slate-500 dark:text-slate-400">{{ tr(t.label) }}</dt>
          <dd class="text-2xl font-bold">{{ t.value }}</dd>
          <dd class="text-[11px] text-slate-500 dark:text-slate-400">{{ tr('Same hours a week ago: {n}', { n: t.before }) }}</dd>
        </div>
      </dl>
    </div>

    <div v-if="today">
      <h2 class="font-semibold text-sm mb-2">{{ tr('Busiest boards today') }}</h2>
      <p v-if="!today.boards.length" class="text-sm text-slate-500 dark:text-slate-400">{{ tr('No board submissions yet today.') }}</p>
      <ul v-else class="border border-slate-200 dark:border-slate-800 rounded-xl divide-y divide-slate-100 dark:divide-slate-800">
        <li v-for="b in today.boards" :key="b.slug">
          <component :is="linkBoards ? RouterLink : 'div'" v-bind="linkBoards ? { to: `/boards/${b.slug}` } : {}"
                     class="flex flex-wrap items-baseline gap-x-3 px-4 py-2.5 text-sm" :class="linkBoards ? 'hover:bg-slate-50 dark:hover:bg-slate-800/60' : ''">
            <span class="font-medium flex-1 min-w-40 truncate">{{ b.title }}</span>
            <span class="text-xs text-slate-500 dark:text-slate-400 tabular-nums">
              {{ tr('{s} people · {n} submissions · {a} accepted · last {time}', { s: b.students, n: b.submissions, a: b.accepted, time: clock(b.lastAt) }) }}
            </span>
          </component>
        </li>
      </ul>
    </div>
  </div>
</template>
