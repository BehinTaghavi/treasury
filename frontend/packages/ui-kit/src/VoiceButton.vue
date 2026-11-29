<script setup lang="ts">
/**
 * The microphone beside a text field, the accounting system's VoiceButton (owner, 29 Nov 2026: the treasury uses the accounting
 * system's microphone, for one way of working in both): one click listens, the next stops; what was said is emitted as text for the
 * field. Shown only where the browser can recognise speech (voice.ts).
 */
import { computed, onBeforeUnmount, ref } from 'vue'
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
const title = computed(() => (listening.value ? t('در حال شنیدن… برای پایان کلیک کنید', 'Listening… click to stop') : t('گفتن به جای تایپ', 'Say it instead of typing')))

function toggle() {
  if (listening.value) dictation?.stop()
  else dictation?.start()
}

onBeforeUnmount(() => { if (listening.value) dictation?.stop() })
</script>

<template>
  <button
    v-if="supported" type="button" :class="['tr-voice', { on: listening }]" :disabled="disabled" :aria-pressed="listening"
    :title="title" :aria-label="t('ورود صوتی', 'Dictate')" @click="toggle">
    <span aria-hidden="true">🎤</span>
  </button>
</template>

<style scoped>
/* The accounting system's look (ledger.css, .lg-voice): a small white button, red and pulsing while it listens. */
.tr-voice { flex: 0 0 auto; padding: .25rem .5rem; border: 1px solid #cbd2d9; border-radius: var(--tr-field-radius, 6px); background: #fff; color: #1f2933;
  line-height: 1; font: inherit; cursor: pointer; }
.tr-voice:hover:not(:disabled) { background: #f0f3f8; }
.tr-voice:disabled { opacity: .5; cursor: default; }
.tr-voice.on { background: #fdecea; border-color: #b42318; animation: tr-voice-pulse 1.2s ease-in-out infinite; }
@keyframes tr-voice-pulse { 50% { box-shadow: 0 0 0 4px rgba(180, 35, 24, .18); } }
</style>
