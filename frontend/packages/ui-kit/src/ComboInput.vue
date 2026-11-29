<script setup lang="ts">
/**
 * A text box with a list beside it: the ▾ arrow (or ↓) opens the whole list, choosing an entry writes it into the box, and the text
 * stays free to change or to type from scratch. Used for «بابت» (owner's report no. 6, item 4): a purpose is chosen from the purposes
 * of its group, may be edited after it was chosen, or typed outside the list; a text that is not in the list is marked as new, and
 * the form adds it to the list when it is saved (decision of 10 Nov 2026).
 * The model is the text itself, never an id — the receipt keeps the purpose as it was written.
 */
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { searchKey, type Locale } from './format'
import { appendDictation } from './voice'
import VoiceButton from './VoiceButton.vue'

const props = withDefaults(defineProps<{
  modelValue: string
  options: string[]
  placeholder?: string
  disabled?: boolean
  /** Required field: drawn with a red frame. */
  required?: boolean
  ariaLabel?: string
  maxlength?: number
  /** Shown under the box while its text is not one of the options, e.g. «بابت تازه: با ثبت به فهرست اضافه می‌شود». */
  newHint?: string
  /** Shown in the open list when it has no entry. */
  noneText?: string
  /**
   * The accounting system's microphone beside the box (owner's report of 28 Nov 2026, item 4: «بابت» can also be spoken; his choice
   * of 29 Nov 2026: the accounting system's button). What is said is added to the text.
   */
  voice?: boolean
  locale?: Locale
}>(), { placeholder: '', disabled: false, required: false, ariaLabel: undefined, maxlength: undefined, newHint: '', noneText: '—', voice: false, locale: 'fa' })
const emit = defineEmits<{ 'update:modelValue': [string] }>()

const open = ref(false)
/** Typing narrows the list; the arrow shows all of it again. */
const narrowed = ref(false)
const active = ref(-1)
const rootEl = ref<HTMLElement | null>(null)
const inputEl = ref<HTMLInputElement | null>(null)
const listEl = ref<HTMLElement | null>(null)
const id = `ci-${Math.random().toString(36).slice(2, 9)}`

const key = computed(() => searchKey(props.modelValue))
const shown = computed(() => (narrowed.value && key.value ? props.options.filter(o => searchKey(o).includes(key.value)) : props.options))
const isNew = computed(() => key.value !== '' && !props.options.some(o => searchKey(o) === key.value))

function onOutside(e: PointerEvent) {
  if (open.value && rootEl.value && !rootEl.value.contains(e.target as Node)) open.value = false
}
onMounted(() => document.addEventListener('pointerdown', onOutside, true))
onBeforeUnmount(() => document.removeEventListener('pointerdown', onOutside, true))

function showAll() {
  if (props.disabled) return
  narrowed.value = false
  active.value = props.options.findIndex(o => searchKey(o) === key.value)
  open.value = true
}
function toggle() {
  if (open.value) { open.value = false; return }
  inputEl.value?.focus()
  showAll()
}
function onInput(e: Event) {
  emit('update:modelValue', (e.target as HTMLInputElement).value)
  narrowed.value = true
  active.value = -1
  open.value = true
}
function pick(option: string) {
  emit('update:modelValue', option)
  open.value = false
  inputEl.value?.focus()
}
const voiceError = ref('')
function dictated(spoken: string) {
  voiceError.value = ''
  const text = appendDictation(props.modelValue ?? '', spoken)
  emit('update:modelValue', props.maxlength ? text.slice(0, props.maxlength) : text)
}
function onKey(e: KeyboardEvent) {
  if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
    e.preventDefault()
    if (!open.value) return showAll()
    const n = shown.value.length
    if (n) active.value = (active.value + (e.key === 'ArrowDown' ? 1 : -1) + n) % n
    listEl.value?.querySelector<HTMLElement>(`[data-index="${active.value}"]`)?.scrollIntoView({ block: 'nearest' })
  } else if (e.key === 'Enter' && open.value && active.value >= 0 && shown.value[active.value] !== undefined) {
    // Enter chooses the marked entry; with no entry marked it is left to the form (Ctrl+Enter saves).
    e.preventDefault()
    e.stopPropagation()
    pick(shown.value[active.value]!)
  } else if (e.key === 'Escape' && open.value) {
    e.preventDefault()
    open.value = false
  }
}
</script>

<template>
  <span ref="rootEl" class="ci" :class="{ required, disabled, open }" :data-empty="modelValue ? undefined : ''" @focusout="(e: FocusEvent) => { if (!(e.currentTarget as HTMLElement).contains(e.relatedTarget as Node)) open = false }">
    <span class="ci-row">
    <span class="ci-box">
      <input ref="inputEl" :id="id" role="combobox" :aria-expanded="open" :aria-controls="`${id}-list`" :aria-label="ariaLabel" :aria-required="required || undefined"
             :value="modelValue" :placeholder="placeholder" :disabled="disabled" :maxlength="maxlength" autocomplete="off" @input="onInput" @keydown="onKey" />
      <button type="button" class="ci-arrow" tabindex="-1" :disabled="disabled" :aria-label="ariaLabel" @mousedown.prevent="toggle">
        <svg viewBox="0 0 20 20" width="16" height="16" aria-hidden="true"><path d="M5 7.5l5 5 5-5" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" /></svg>
      </button>
      <ul v-if="open" :id="`${id}-list`" ref="listEl" role="listbox" class="ci-list">
        <li v-for="(o, i) in shown" :key="o" role="option" :data-index="i" :aria-selected="searchKey(o) === key" :class="{ active: i === active }"
            @mousedown.prevent="pick(o)" @mousemove="active = i">{{ o }}</li>
        <li v-if="!shown.length" class="ci-none">{{ noneText }}</li>
      </ul>
    </span>
    <VoiceButton v-if="voice" :locale="locale" :disabled="disabled" @text="dictated" @error="m => (voiceError = m)" />
    </span>
    <small v-if="voiceError" class="ci-voice-error" role="status">{{ voiceError }}</small>
    <small v-if="newHint && isNew" class="ci-new">{{ newHint }}</small>
  </span>
</template>

<style scoped>
.ci { display: flex; flex-direction: column; gap: .15rem; min-width: 0; }
.ci-row { display: flex; gap: .3rem; align-items: stretch; min-width: 0; }
.ci-box { position: relative; display: flex; flex: 1 1 auto; min-width: 0; }
.ci-voice-error { color: #b42318; font-size: .78rem; }
.ci input { flex: 1; min-width: 0; box-sizing: border-box; min-height: var(--tr-field-h, 0); padding: var(--tr-field-pad, .45rem .5rem); border: 1px solid var(--tr-field-border, #cbd2d9);
  border-radius: var(--tr-field-radius, 6px); font: inherit; background: #fff; }
.ci:dir(rtl) input { padding-left: 2.3rem; }
.ci:dir(ltr) input { padding-right: 2.3rem; }
.ci input:focus { outline: 2px solid #2563eb; outline-offset: 1px; }
/* Owner's report of 28 Nov 2026, item 3: the same clear arrow as the list boxes (SearchSelect). */
.ci-arrow { position: absolute; inset-inline-end: 2px; top: 2px; bottom: 2px; width: 1.9rem; border: 0; border-inline-start: 1px solid #e4e7eb; border-start-end-radius: 5px; border-end-end-radius: 5px; background: #f5f7fa; color: #1f2933; cursor: pointer; padding: 0; display: flex; align-items: center; justify-content: center; }
.ci-arrow:hover:not(:disabled) { background: #e8f0fe; color: #1d4ed8; }
.ci.open .ci-arrow svg { transform: rotate(180deg); }
.ci-list { position: absolute; z-index: 20; inset-inline: 0; top: calc(100% + 2px); max-height: 16rem; overflow-y: auto; margin: 0; padding: .25rem 0; list-style: none; background: #fff;
  border: 1px solid #cbd2d9; border-radius: 6px; box-shadow: 0 6px 18px rgba(15, 23, 42, .12); }
.ci-list li { padding: .35rem .6rem; cursor: pointer; }
.ci-list li.active { background: #e8effc; }
.ci-list li[aria-selected="true"] { font-weight: 600; }
.ci-none { color: #9aa5b1; cursor: default; }
.ci-new { color: #7a5200; font-size: .78rem; line-height: 1.5; }
</style>
