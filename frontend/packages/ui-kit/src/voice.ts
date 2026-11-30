/**
 * Dictation for a text field, the same as the accounting system's (owner, 29 Nov 2026: «برای رعایت یکنواختی از ورژن میکروفن حسابداری
 * برای خزانه داری استفاده فرمایید، کار با آن بهتر است»; the accounting system's lib/voice.ts of 22 Nov 2026). A microphone button stands
 * beside the field (VoiceButton.vue, VoiceInput.vue): one click listens, the next stops, and what was said is added to the field as text,
 * where it can be corrected like typed text. It replaces the floating microphone of 28 Nov 2026, which appeared on whichever box held the
 * cursor.
 * The browser's own speech recognition (Web Speech API) turns the sound into text: it exists in Chrome and Edge, needs the microphone
 * permission and an internet connection — the browser sends the sound to its maker's speech service (owner's answer to QR2: the
 * browser's service now, a speech engine on the company's server later if needed). This code only ever sees the recognised text, never
 * the sound. Where the browser has none, the button is simply not shown and typing works as before.
 */
import type { Locale } from './format'

interface RecognitionResult { isFinal: boolean; 0: { transcript: string } }
interface RecognitionEvent { resultIndex: number; results: ArrayLike<RecognitionResult> }
interface Recognition {
  lang: string; continuous: boolean; interimResults: boolean
  onresult: ((e: RecognitionEvent) => void) | null
  onerror: ((e: { error: string }) => void) | null
  onend: (() => void) | null
  start(): void
  stop(): void
}
type RecognitionClass = new () => Recognition

function recognitionClass(win: unknown): RecognitionClass | undefined {
  const w = win as { SpeechRecognition?: RecognitionClass; webkitSpeechRecognition?: RecognitionClass } | undefined
  return w?.SpeechRecognition ?? w?.webkitSpeechRecognition
}

export function dictationSupported(win: unknown = globalThis): boolean {
  return recognitionClass(win) !== undefined
}

/** The browser's error names as codes of `i18n.ts`. */
export function voiceErrorCode(error: string): string | null {
  if (error === 'aborted') return null
  if (error === 'not-allowed' || error === 'service-not-allowed') return 'Voice.NotAllowed'
  if (error === 'no-speech') return 'Voice.NoSpeech'
  if (error === 'network') return 'Voice.Network'
  return 'Voice.Failed'
}

/** What was said is added to what the field already holds, with one space between. */
export function appendDictation(current: string | null | undefined, spoken: string): string {
  return [(current ?? '').trim(), spoken.trim()].filter(Boolean).join(' ')
}

export interface Dictation { start(): void; stop(): void }

/**
 * One dictation: `onText` gets each finished phrase, `onListening` says when the microphone is open, `onError` gets a code.
 * Returns null where the browser cannot recognise speech.
 */
export function createDictation(
  options: { locale: Locale; onText: (text: string) => void; onListening: (on: boolean) => void; onError: (code: string) => void },
  win: unknown = globalThis,
): Dictation | null {
  const Recognizer = recognitionClass(win)
  if (!Recognizer) return null
  const r = new Recognizer()
  r.lang = options.locale === 'fa' ? 'fa-IR' : 'en-US'
  r.continuous = false
  r.interimResults = false
  r.onresult = e => {
    for (let i = e.resultIndex; i < e.results.length; i++) {
      const result = e.results[i]!
      if (result.isFinal && result[0].transcript.trim()) options.onText(result[0].transcript.trim())
    }
  }
  r.onerror = e => {
    const code = voiceErrorCode(e.error)
    if (code) options.onError(code)
  }
  r.onend = () => options.onListening(false)
  return {
    start() {
      try {
        r.start()
        options.onListening(true)
      } catch {
        options.onError('Voice.Failed')
      }
    },
    stop: () => r.stop(),
  }
}
