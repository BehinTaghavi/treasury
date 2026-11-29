<script setup lang="ts">
/**
 * A Jalali date box with a calendar beside it (owner's report of 28 Nov 2026, item 6: "دیت پیکر مناسب در کنار فیلدهای تاریخ"; his
 * answer the same day: a calendar icon beside every date field, a Shamsi month with Persian digits, Fridays in red, a «امروز» button,
 * and typing the date stays possible). The model is the text "1405/09/08"; whatever is typed — Persian or Arabic digits, «/», «.» or
 * «٫» — is tidied to that form when the box is left, if it is a real date. `min` and `max` (same form) grey out the days outside them.
 */
import { computed, nextTick, onBeforeUnmount, ref, useId, watch } from 'vue'
import type { Locale } from './format'
import { normaliseJalali } from './format'
import { jalaliMonthNames, jalaliText, monthLength, parseJalaliText, todayInIran, weekColumn, weekDayNames } from './jalali'

defineOptions({ inheritAttrs: false })
const props = withDefaults(defineProps<{ modelValue: string | null | undefined; locale?: Locale; min?: string | null; max?: string | null; disabled?: boolean; readonly?: boolean }>(),
  { locale: 'fa', min: null, max: null, disabled: false, readonly: false })
const emit = defineEmits<{ 'update:modelValue': [string] }>()

const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const num = (n: number) => (fa.value ? n.toLocaleString('fa-IR', { useGrouping: false }) : String(n))
const id = useId()

const open = ref(false)
const shown = ref({ year: 1405, month: 1 })
const rootEl = ref<HTMLElement | null>(null)
const popEl = ref<HTMLElement | null>(null)
const shift = ref(0)

const selected = computed(() => { const n = normaliseJalali(props.modelValue ?? ''); return n ? parseJalaliText(n) : null })
const today = computed(() => todayInIran())
const todayText = computed(() => jalaliText(today.value))
const minText = computed(() => (props.min ? normaliseJalali(props.min) : null))
const maxText = computed(() => (props.max ? normaliseJalali(props.max) : null))

/** The weeks of the month shown, Saturday first; empty cells before the 1st. */
const cells = computed(() => {
  const { year, month } = shown.value
  const first = weekColumn(year, month, 1)
  const days = monthLength(year, month)
  const list: ({ day: number; text: string; friday: boolean; off: boolean } | null)[] = Array.from({ length: first }, () => null)
  for (let day = 1; day <= days; day++) {
    const text = jalaliText({ year, month, day })
    list.push({ day, text, friday: (first + day - 1) % 7 === 6, off: (!!minText.value && text < minText.value) || (!!maxText.value && text > maxText.value) })
  }
  return list
})

async function toggle() {
  if (props.disabled || props.readonly) return
  if (open.value) { open.value = false; return }
  const s = selected.value ?? today.value
  shown.value = { year: s.year, month: s.month }
  open.value = true
  shift.value = 0
  await nextTick()
  // Keep the calendar on the screen on a phone (ADR 0006): move it sideways if it would stick out.
  const r = popEl.value?.getBoundingClientRect()
  if (r) shift.value = r.left < 8 ? 8 - r.left : r.right > window.innerWidth - 8 ? window.innerWidth - 8 - r.right : 0
}
function move(by: number) {
  let { year, month } = shown.value
  month += by
  if (month < 1) { month = 12; year-- } else if (month > 12) { month = 1; year++ }
  shown.value = { year, month }
}
function pick(text: string) {
  emit('update:modelValue', text)
  open.value = false
  rootEl.value?.querySelector('input')?.focus()
}
function onInput(e: Event) { emit('update:modelValue', (e.target as HTMLInputElement).value) }
function tidy() {
  const n = normaliseJalali(props.modelValue ?? '')
  if (n && n !== props.modelValue) emit('update:modelValue', n)
}
function onKey(e: KeyboardEvent) {
  if (e.key === 'Escape' && open.value) { e.stopPropagation(); open.value = false }
  else if (e.key === 'ArrowDown' && e.altKey) { e.preventDefault(); void toggle() }
}
/** A click or tap anywhere else, or Esc, closes the calendar (as the list boxes do, owner 14 Nov 2026). */
function onOutside(e: PointerEvent) { if (open.value && !rootEl.value?.contains(e.target as Node)) open.value = false }
function onEsc(e: KeyboardEvent) { if (e.key === 'Escape' && open.value) open.value = false }
watch(open, o => {
  if (o) { document.addEventListener('pointerdown', onOutside, true); document.addEventListener('keydown', onEsc) }
  else { document.removeEventListener('pointerdown', onOutside, true); document.removeEventListener('keydown', onEsc) }
})
onBeforeUnmount(() => { document.removeEventListener('pointerdown', onOutside, true); document.removeEventListener('keydown', onEsc) })
function onFocusOut(e: FocusEvent) {
  if (!rootEl.value?.contains(e.relatedTarget as Node)) { open.value = false; tidy() }
}
</script>

<template>
  <span ref="rootEl" class="di" :class="{ disabled }" @focusout="onFocusOut" @keydown="onKey">
    <input v-bind="$attrs" :value="modelValue ?? ''" dir="ltr" inputmode="numeric" autocomplete="off" :disabled="disabled" :readonly="readonly"
           :aria-expanded="open" :aria-controls="open ? `${id}-cal` : undefined" @input="onInput" @change="tidy" />
    <button type="button" class="di-btn" :disabled="disabled || readonly" :title="t('تقویم', 'Calendar')" :aria-label="t('باز کردن تقویم', 'Open the calendar')"
            @mousedown.prevent @click="toggle">
      <svg viewBox="0 0 20 20" width="16" height="16" aria-hidden="true"><rect x="2.5" y="4" width="15" height="13.5" rx="2" fill="none" stroke="currentColor" stroke-width="1.6" /><path d="M2.5 8h15M6.5 2.5v3M13.5 2.5v3" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" /></svg>
    </button>
    <div v-if="open" :id="`${id}-cal`" ref="popEl" class="di-pop" role="dialog" :aria-label="t('تقویم شمسی', 'Jalali calendar')" :dir="fa ? 'rtl' : 'ltr'"
         :style="{ transform: shift ? `translateX(${shift}px)` : undefined }" tabindex="-1">
      <div class="di-head">
        <button type="button" class="di-nav" :aria-label="t('ماه قبل', 'Previous month')" @click="move(-1)">{{ fa ? '›' : '‹' }}</button>
        <strong>{{ fa ? jalaliMonthNames[shown.month - 1]![0] : jalaliMonthNames[shown.month - 1]![1] }} {{ num(shown.year) }}</strong>
        <button type="button" class="di-nav" :aria-label="t('ماه بعد', 'Next month')" @click="move(1)">{{ fa ? '‹' : '›' }}</button>
      </div>
      <div class="di-grid" role="grid">
        <span v-for="(w, i) in weekDayNames" :key="'w' + i" class="di-wd" :class="{ friday: i === 6 }" :title="fa ? w[1] : w[2]">{{ fa ? w[0] : w[2] }}</span>
        <template v-for="(c, i) in cells" :key="i">
          <span v-if="!c" />
          <button v-else type="button" class="di-day" :disabled="c.off"
                  :class="{ friday: c.friday, today: c.text === todayText, chosen: selected && c.text === jalaliText(selected) }"
                  :aria-label="c.text" @click="pick(c.text)">{{ num(c.day) }}</button>
        </template>
      </div>
      <div class="di-foot">
        <button type="button" class="di-link" :disabled="(!!minText && todayText < minText) || (!!maxText && todayText > maxText)" @click="pick(todayText)">{{ t('امروز', 'Today') }}</button>
        <button type="button" class="di-link" @click="open = false">{{ t('بستن', 'Close') }}</button>
      </div>
    </div>
  </span>
</template>

<style scoped>
.di { position: relative; display: block; }
.di > input { width: 100%; box-sizing: border-box; padding: .45rem .5rem; border: 1px solid #cbd2d9; border-radius: 6px; font: inherit; background: #fff; color: inherit; }
.di > input:focus { outline: 2px solid #2563eb; outline-offset: 1px; }
.di > input:disabled { background: #f5f7fa; color: #52606d; }
/* The box is written left to right; the icon sits at its right edge, out of the way of the digits. */
.di-btn { position: absolute; right: 2px; top: 2px; bottom: 2px; width: 1.8rem; border: 0; border-left: 1px solid #e4e7eb; background: transparent; color: #2563eb; cursor: pointer; padding: 0; display: flex; align-items: center; justify-content: center; }
.di > input { padding-right: 2.1rem; }
.di-btn:disabled { color: #9aa5b1; cursor: default; }
.di-pop { position: absolute; z-index: 30; top: calc(100% + 4px); inset-inline-start: 0; width: 16.5rem; max-width: calc(100vw - 16px); box-sizing: border-box; background: #fff; border: 1px solid #cbd2d9; border-radius: 8px; box-shadow: 0 8px 22px rgba(31, 41, 51, .18); padding: .5rem; font-family: Vazirmatn, Tahoma, sans-serif; color: #1f2933; }
.di-head { display: flex; align-items: center; justify-content: space-between; margin-bottom: .35rem; }
.di-nav { width: 2rem; height: 2rem; border: 1px solid #e4e7eb; border-radius: 6px; background: #f5f7fa; font-size: 1.2rem; line-height: 1; cursor: pointer; color: #1f2933; }
.di-grid { display: grid; grid-template-columns: repeat(7, 1fr); gap: 2px; text-align: center; }
.di-wd { font-size: .78rem; color: #52606d; padding: .2rem 0; }
.di-day { height: 2.05rem; border: 1px solid transparent; border-radius: 6px; background: transparent; font: inherit; cursor: pointer; color: #1f2933; padding: 0; }
.di-day:hover:not(:disabled) { background: #e8f0fe; }
.di-day:disabled { color: #cbd2d9; cursor: default; }
.friday { color: #c81e1e; }
.di-day.today { border-color: #2563eb; }
.di-day.chosen { background: #2563eb; color: #fff; }
.di-foot { display: flex; justify-content: space-between; margin-top: .4rem; }
.di-link { border: 0; background: transparent; color: #1d4ed8; cursor: pointer; font: inherit; padding: .25rem .4rem; }
.di-link:disabled { color: #9aa5b1; cursor: default; }
</style>

<style>
/* A required date (label marked .req, as on every form) gets the same red frame as the other required boxes. Not scoped: the class
   belongs to the screen around the box. */
.req > .di > input, .req > span + .di > input { border-color: #d64545; box-shadow: inset 0 0 0 1px #f5c2c2; }
</style>
