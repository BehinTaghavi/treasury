import { describe, expect, it } from 'vitest'
import { appendDictation, createDictation, dictationSupported, voiceErrorCode } from './voice'
import { hasTranslation } from './i18n'

class FakeRecognition {
  static last: FakeRecognition
  lang = ''
  continuous = true
  interimResults = true
  onresult: ((e: unknown) => void) | null = null
  onerror: ((e: { error: string }) => void) | null = null
  onend: (() => void) | null = null
  started = false
  constructor() { FakeRecognition.last = this }
  start() { this.started = true }
  stop() { this.started = false; this.onend?.() }
  say(transcript: string, isFinal = true) { this.onresult?.({ resultIndex: 0, results: [{ isFinal, 0: { transcript } }] }) }
}

// Owner, 29 Nov 2026: the treasury takes the accounting system's microphone (its lib/voice.ts and tests of 22 Nov 2026).
describe('dictation beside a text field, as in the accounting system', () => {
  it('is offered only where the browser can recognise speech', () => {
    expect(dictationSupported({})).toBe(false)
    expect(dictationSupported({ webkitSpeechRecognition: FakeRecognition })).toBe(true)
    expect(createDictation({ locale: 'fa', onText: () => {}, onListening: () => {}, onError: () => {} }, {})).toBeNull()
  })

  it('listens in Persian, once per click, and hands over each finished phrase', () => {
    const heard: string[] = []
    const states: boolean[] = []
    const d = createDictation({ locale: 'fa', onText: t => heard.push(t), onListening: on => states.push(on), onError: () => {} }, { SpeechRecognition: FakeRecognition })!
    d.start()
    const r = FakeRecognition.last
    expect([r.lang, r.started, r.continuous, r.interimResults]).toEqual(['fa-IR', true, false, false])
    r.say('بابت خرید', false) // not finished yet
    r.say(' بابت خرید ملزومات اداری ')
    d.stop()
    expect(heard).toEqual(['بابت خرید ملزومات اداری'])
    expect(states).toEqual([true, false])
  })

  it('adds what was said to what the field already holds', () => {
    expect(appendDictation('', 'بابت اجاره')).toBe('بابت اجاره')
    expect(appendDictation(null, 'بابت اجاره')).toBe('بابت اجاره')
    expect(appendDictation('بابت اجاره ', ' مهر ماه')).toBe('بابت اجاره مهر ماه')
  })

  it('names every failure with a code that has Persian and English text', () => {
    const errors: string[] = []
    const d = createDictation({ locale: 'en', onText: () => {}, onListening: () => {}, onError: c => errors.push(c) }, { SpeechRecognition: FakeRecognition })!
    d.start()
    for (const e of ['not-allowed', 'no-speech', 'network', 'audio-capture', 'aborted']) FakeRecognition.last.onerror?.({ error: e })
    expect(errors).toEqual(['Voice.NotAllowed', 'Voice.NoSpeech', 'Voice.Network', 'Voice.Failed'])
    expect(voiceErrorCode('aborted')).toBeNull()
    expect(errors.every(hasTranslation)).toBe(true)
  })
})
