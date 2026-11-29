import { describe, expect, it } from 'vitest'
import { acceptsDictation, insertDictated } from './dictation'

/** A stand-in for a text box: enough of HTMLInputElement for the two functions. */
function box(tag: 'INPUT' | 'TEXTAREA', attrs: Record<string, string> = {}, value = '', extra: Partial<{ readOnly: boolean; maxLength: number; noMic: boolean }> = {}) {
  const events: string[] = []
  const el = {
    tagName: tag, readOnly: extra.readOnly ?? false, disabled: false, maxLength: extra.maxLength ?? -1, value,
    selectionStart: value.length, selectionEnd: value.length,
    getAttribute: (n: string) => attrs[n] ?? null,
    closest: (sel: string) => (sel === '[data-no-mic]' && extra.noMic ? el : null),
    setSelectionRange(a: number, b: number) { el.selectionStart = a; el.selectionEnd = b },
    dispatchEvent(e: Event) { events.push(e.type); return true },
    events,
  }
  return el as unknown as HTMLInputElement & { events: string[] }
}

// Owner's report of 28 Nov 2026, items 4 and 11: a microphone on the treasury's text fields.
describe('microphone on text boxes', () => {
  it('is offered on free-text boxes only', () => {
    expect(acceptsDictation(box('INPUT'))).toBe(true) // «توضیحات», «بابت»
    expect(acceptsDictation(box('TEXTAREA'))).toBe(true)
    expect(acceptsDictation(box('INPUT', { type: 'search' }))).toBe(true)
    expect(acceptsDictation(box('INPUT', { dir: 'ltr' }))).toBe(false) // dates, Sheba, card numbers
    expect(acceptsDictation(box('INPUT', { inputmode: 'numeric' }))).toBe(false) // amounts
    expect(acceptsDictation(box('INPUT', { role: 'combobox' }))).toBe(false) // list boxes
    expect(acceptsDictation(box('INPUT', { type: 'checkbox' }))).toBe(false)
    expect(acceptsDictation(box('INPUT', {}, '', { readOnly: true }))).toBe(false)
    expect(acceptsDictation(box('INPUT', {}, '', { noMic: true }))).toBe(false)
    expect(acceptsDictation(null)).toBe(false)
  })
  it('adds what was said at the cursor, as typing would', () => {
    const b = box('INPUT', {}, 'خرید')
    insertDictated(b, ' ورق فولادی ')
    expect(b.value).toBe('خرید ورق فولادی')
    expect(b.selectionStart).toBe(b.value.length)
    expect(b.events).toEqual(['input'])
    const short = box('INPUT', {}, '', { maxLength: 5 })
    insertDictated(short, 'پرداخت قسط')
    expect(short.value).toBe('پرداخت'.slice(0, 5))
    insertDictated(short, '   ')
    expect(short.events).toEqual(['input'])
  })
})
