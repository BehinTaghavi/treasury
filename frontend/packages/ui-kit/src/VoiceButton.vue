<script setup lang="ts">
/**
 * The microphone beside a text field: one click listens, the next stops; what was said goes to the field as text. Shown only where
 * the browser can recognise speech (see voice.ts). Owner, 29 Nov 2026: the same button as the accounting system's
 * (`frontend/remotes/ledger/src/VoiceButton.vue`), so both systems look and work alike.
 */
import { onBeforeUnmount, ref } from 'vue'
import type { Locale } from './format'
import { translate } from './i18n'
import { createDictation, dictationSupported } from './voice'

const props = withDefaults(defineProps<{ locale?: Locale; disabled?: boolean }>(), { locale: 'fa', disabled: false })
const emit = defineEmits<{ text: [spoken: string]; error: [message: string] }>()
const supported = dictationSupported()
const listening = ref(false)
const dictation = createDictation({
  locale: props.locale,
  onText: spoken => emit('text', spoken),
  onListening: on => { listening.value = on },
  onError: code => emit('error', translate(code, props.locale)),
})
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)

function toggle() {
  if (listening.value) dictation?.stop()
  else dictation?.start()
}

onBeforeUnmount(() => { if (listening.value) dictation?.stop() })
</script>

<template>
  <button
    v-if="supported" type="button" :class="['tr-voice', { on: listening }]" :disabled="disabled" :aria-pressed="listening"
    :title="listening ? t('در حال شنیدن… برای پایان کلیک کنید', 'Listening… click to stop') : t('گفتن به جای تایپ', 'Say it instead of typing')"
    :aria-label="t('ورود صوتی', 'Dictate')" @click="toggle">
    <span aria-hidden="true">🎤</span>
  </button>
</template>

<style scoped>
/* As in the accounting system (ledger.css, .lg-voice). */
.tr-voice { padding: .25rem .5rem; border: 1px solid #cbd2d9; border-radius: 6px; background: #fff; color: #1f2933; font: inherit; line-height: 1; cursor: pointer; }
.tr-voice:disabled { opacity: .5; cursor: default; }
.tr-voice.on { background: #fdecea; border-color: #b42318; animation: tr-voice-pulse 1.2s ease-in-out infinite; }
@keyframes tr-voice-pulse { 50% { box-shadow: 0 0 0 4px rgba(180, 35, 24, .18); } }
</style>
