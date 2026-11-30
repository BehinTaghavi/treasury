<script setup lang="ts">
/**
 * A free-text box with the accounting system's microphone beside it (owner, 29 Nov 2026; voice.ts): the box behaves like a plain
 * <input> (or <textarea> with `multiline`) — every attribute given goes to it — and what is said is added to its text. A failure of the
 * speech service is said under the box; typing always works.
 */
import { ref } from 'vue'
import type { Locale } from './format'
import { appendDictation } from './voice'
import VoiceButton from './VoiceButton.vue'

defineOptions({ inheritAttrs: false })
const props = withDefaults(defineProps<{ modelValue: string | null | undefined; locale?: Locale; multiline?: boolean; disabled?: boolean }>(),
  { locale: 'fa', multiline: false, disabled: false })
const emit = defineEmits<{ 'update:modelValue': [string]; dictated: [string] }>()
const failure = ref('')
const box = ref<HTMLInputElement | HTMLTextAreaElement | null>(null)

function onInput(e: Event) { emit('update:modelValue', (e.target as HTMLInputElement).value) }
function onText(spoken: string) {
  failure.value = ''
  const value = appendDictation(props.modelValue, spoken)
  emit('update:modelValue', value)
  emit('dictated', value)
  box.value?.focus()
}
defineExpose({ focus: () => box.value?.focus() })
</script>

<template>
  <span class="tr-voice-field">
    <span class="tr-with-voice">
      <textarea v-if="multiline" ref="box" v-bind="$attrs" :value="modelValue ?? ''" :disabled="disabled" @input="onInput" />
      <input v-else ref="box" v-bind="$attrs" :value="modelValue ?? ''" :disabled="disabled" @input="onInput" />
      <VoiceButton :locale="locale" :disabled="disabled" @text="onText" @error="m => (failure = m)" />
    </span>
    <small v-if="failure" class="tr-voice-failure" role="status">{{ failure }}</small>
  </span>
</template>

<style scoped>
/* As the accounting system's .lg-with-voice: the box takes the room, the button stands at its end. The box follows the area's
   measures (--tr-field-*), like SearchSelect, so it lines up with the plain boxes beside it. */
.tr-voice-field { display: flex; flex-direction: column; gap: .2rem; min-width: 0; }
.tr-with-voice { display: flex; gap: .3rem; align-items: stretch; min-width: 0; }
.tr-with-voice > input, .tr-with-voice > textarea { flex: 1 1 auto; min-width: 0; box-sizing: border-box; min-height: var(--tr-field-h, 0);
  padding: var(--tr-field-pad, .45rem .5rem); border: 1px solid var(--tr-field-border, #cbd2d9); border-radius: var(--tr-field-radius, 6px);
  font: inherit; font-weight: 400; color: #18233a; background: #fff; }
.tr-with-voice > input:focus, .tr-with-voice > textarea:focus { outline: 2px solid #2a5bd7; outline-offset: 1px; }
.tr-with-voice > input:disabled, .tr-with-voice > textarea:disabled { background: #f5f7fa; color: #52606d; }
.tr-voice-failure { color: #b42318; font-size: .78rem; font-weight: 400; }
</style>
