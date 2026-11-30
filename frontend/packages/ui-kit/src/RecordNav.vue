<script setup lang="ts">
/**
 * The arrows at the top of a treasury form (owner's report of 28 Nov 2026, item 1): first, previous, next and last record, as in the
 * accounting system, and «جدید» back to an empty form. Records are counted in number order (the first is no. 1 of the year); `position`
 * is the index of the record shown, or null while a new one is being entered — then «قبلی» opens the last record.
 */
import { computed } from 'vue'
import type { Locale } from './format'

const props = withDefaults(defineProps<{ position: number | null; count: number; locale?: Locale; label?: string; busy?: boolean }>(),
  { locale: 'fa', label: '', busy: false })
const emit = defineEmits<{ go: [index: number]; new: [] }>()
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const num = (n: number) => (fa.value ? n.toLocaleString('fa-IR') : String(n))

const atFirst = computed(() => props.position === 0)
const atLast = computed(() => props.position !== null && props.position >= props.count - 1)
const none = computed(() => props.count === 0 || props.busy)
function go(i: number) { if (i >= 0 && i < props.count) emit('go', i) }
const prev = () => go(props.position === null ? props.count - 1 : props.position - 1)
const next = () => { if (props.position !== null) go(props.position + 1) }
</script>

<template>
  <div class="rn" role="toolbar" :aria-label="t('حرکت بین رکوردها', 'Move between records')">
    <!-- In Persian the first record is on the right, as the form reads; the arrow glyphs follow the page's direction. -->
    <button type="button" :disabled="none || atFirst" :title="t('اولین رکورد', 'First record')" :aria-label="t('اولین رکورد', 'First record')" @click="go(0)">
      <span aria-hidden="true">{{ fa ? '⇥' : '⇤' }}</span></button>
    <button type="button" :disabled="none || atFirst" :title="t('رکورد قبلی', 'Previous record')" :aria-label="t('رکورد قبلی', 'Previous record')" @click="prev">
      <span aria-hidden="true">{{ fa ? '→' : '←' }}</span></button>
    <span class="rn-pos">
      <template v-if="position === null">{{ t('رکورد جدید', 'New record') }}<span v-if="count" class="rn-muted"> · {{ t(`${num(count)} رکورد ثبت‌شده`, `${count} saved`) }}</span></template>
      <template v-else>{{ label || t(`رکورد ${num(position + 1)} از ${num(count)}`, `Record ${position + 1} of ${count}`) }}</template>
    </span>
    <button type="button" :disabled="none || position === null || atLast" :title="t('رکورد بعدی', 'Next record')" :aria-label="t('رکورد بعدی', 'Next record')" @click="next">
      <span aria-hidden="true">{{ fa ? '←' : '→' }}</span></button>
    <button type="button" :disabled="none || atLast" :title="t('آخرین رکورد', 'Last record')" :aria-label="t('آخرین رکورد', 'Last record')" @click="go(count - 1)">
      <span aria-hidden="true">{{ fa ? '⇤' : '⇥' }}</span></button>
    <button v-if="position !== null" type="button" class="rn-new" @click="emit('new')">{{ t('جدید', 'New') }}</button>
  </div>
</template>

<style scoped>
.rn { display: flex; flex-wrap: wrap; align-items: center; gap: .3rem; margin: .25rem 0 .75rem; font-family: Vazirmatn, Tahoma, sans-serif; }
.rn button { min-width: 2.3rem; height: 2.1rem; border: 1px solid #cbd2d9; border-radius: 6px; background: #fff; color: #1d4ed8; font: inherit; font-size: 1.05rem; cursor: pointer; padding: 0 .5rem; }
.rn button:hover:not(:disabled) { background: #e8f0fe; }
.rn button:disabled { color: #cbd2d9; cursor: default; }
.rn .rn-new { font-size: .9rem; color: #fff; background: #2563eb; border-color: #2563eb; margin-inline-start: .5rem; }
.rn-pos { min-width: 8rem; text-align: center; font-size: .9rem; color: #1f2933; padding: 0 .25rem; }
.rn-muted { color: #7b8794; font-size: .8rem; }
</style>
