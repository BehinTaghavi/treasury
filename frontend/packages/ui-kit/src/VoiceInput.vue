<script setup lang="ts">
/**
 * A text box with the accounting system's microphone beside it (owner's report of 28 Nov 2026, items 4 and 11, and his choice of
 * 29 Nov 2026). Attributes (maxlength, list, placeholder, disabled…) go to the box; what is said is added to what it holds, with
 * one space between, and cut at its maxlength. A failure is said under the box for a few seconds.
 */
import { computed, ref, useAttrs } from 'vue'
import type { Locale } from './format'
import { appendDictation } from './voice'
import VoiceButton from './VoiceButton.vue'

defineOptions({ inheritAttrs: false })
/** `rows`: a box of several lines (textarea), e.g. a description or an address. */
const props = withDefaults(defineProps<{ modelValue: string | null | undefined; locale?: Locale; rows?: number }>(), { locale: 'fa', rows: 0 })
const emit = defineEmits<{ 'update:modelValue': [string] }>()
const attrs = useAttrs()
const disabled = computed(() => attrs.disabled !== undefined && attrs.disabled !== false)
const error = ref('')
let timer: ReturnType<typeof setTimeout> | undefined

function dictated(spoken: string) {
  error.value = ''
  let text = appendDictation(props.modelValue ?? '', spoken)
  const max = Number(attrs.maxlength ?? 0)
  if (max > 0) text = text.slice(0, max)
  emit('update:modelValue', text)
}
function failed(message: string) {
  error.value = message
  clearTimeout(timer)
  timer = setTimeout(() => { error.value = '' }, 6000)
}
</script>

<template>
  <span class="tr-with-voice">
    <span class="row">
      <textarea v-if="rows" v-bind="$attrs" :rows="rows" :value="modelValue ?? ''" @input="emit('update:modelValue', ($event.target as HTMLTextAreaElement).value)" />
      <input v-else v-bind="$attrs" :value="modelValue ?? ''" @input="emit('update:modelValue', ($event.target as HTMLInputElement).value)" />
      <VoiceButton :locale="locale" :disabled="disabled" @text="dictated" @error="failed" />
    </span>
    <small v-if="error" class="voice-error" role="status">{{ error }}</small>
  </span>
</template>

<style scoped>
.tr-with-voice { display: block; min-width: 0; }
.row { display: flex; gap: .3rem; align-items: stretch; }
.row > textarea { resize: vertical; }
.row > input, .row > textarea { flex: 1 1 auto; min-width: 0; width: 100%; box-sizing: border-box; padding: .45rem .5rem; border: 1px solid #cbd2d9; border-radius: 6px; font: inherit; background: #fff; color: inherit; }
.row > input:focus, .row > textarea:focus { outline: 2px solid #2563eb; outline-offset: 1px; }
.row > input:disabled, .row > textarea:disabled { background: #f5f7fa; color: #52606d; }
.voice-error { display: block; color: #b42318; font-size: .8rem; margin-top: .2rem; }
</style>

<style>
/* A required text box (label marked .req, as on every form) keeps its red frame. Not scoped: the class belongs to the screen. */
.req > .tr-with-voice > .row > input, .req > span + .tr-with-voice > .row > input, .row > textarea { border-color: #d64545; box-shadow: inset 0 0 0 1px #f5c2c2; }
</style>
