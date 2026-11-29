/**
 * A microphone on the text fields (owner's report of 28 Nov 2026, items 4 and 11: "در تمام فیلد های متنی خزانه داری میکروفن قرارداده
 * شود"; his answer the same day: the browser's own speech recognition now, a speech engine on the company's server later if needed).
 *
 * Installed once by the shell, it covers every screen: when the cursor is in a text box (an <input> of type text or search, or a
 * <textarea>) a small microphone button appears at its edge; pressing it listens in Persian (or English) and adds what was said where
 * the cursor is, as if typed, so the screen's own handling (v-model, the purpose list of «بابت») works unchanged. Boxes for digits and
 * codes are left out: those written left to right (dates, Sheba, card and account numbers), numeric ones, read-only ones and list
 * boxes. A box can opt out with `data-no-mic`.
 *
 * Chrome and Edge send the sound to their maker's service to turn it into text (Google, Microsoft); without that service — no
 * internet, the service not reachable from Iran, or another browser — the button is not shown or says why it failed. Browsers allow
 * the microphone only on https or on the computer itself (localhost).
 */
import type { Locale } from './format'

interface RecognitionResult { readonly isFinal: boolean; readonly 0: { readonly transcript: string } }
interface RecognitionEvent { readonly resultIndex: number; readonly results: ArrayLike<RecognitionResult> }
interface Recognition {
  lang: string; interimResults: boolean; continuous: boolean
  onresult: ((e: RecognitionEvent) => void) | null; onerror: ((e: { error: string }) => void) | null; onend: (() => void) | null
  start(): void; stop(): void; abort(): void
}
type RecognitionCtor = new () => Recognition

function recognitionCtor(w: Window): RecognitionCtor | null {
  const x = w as unknown as { SpeechRecognition?: RecognitionCtor; webkitSpeechRecognition?: RecognitionCtor }
  return x.SpeechRecognition ?? x.webkitSpeechRecognition ?? null
}

/** Whether this browser can take dictation here (speech recognition present, page on https or localhost). */
export function dictationAvailable(w: Window = window): boolean {
  return !!recognitionCtor(w) && w.isSecureContext
}

/** Text boxes a microphone suits: free text, not digits, codes or list boxes. */
export function acceptsDictation(el: Element | null): el is HTMLInputElement | HTMLTextAreaElement {
  if (!el) return false
  if (el.closest('[data-no-mic]')) return false
  const box = el as HTMLInputElement
  if (box.readOnly || box.disabled) return false
  if (el.tagName === 'TEXTAREA') return true
  if (el.tagName !== 'INPUT') return false
  const type = (box.getAttribute('type') ?? 'text').toLowerCase()
  if (type !== 'text' && type !== 'search') return false
  if (box.getAttribute('role') === 'combobox') return false
  const mode = (box.getAttribute('inputmode') ?? '').toLowerCase()
  if (mode === 'numeric' || mode === 'decimal' || mode === 'tel') return false
  if ((box.getAttribute('dir') ?? '').toLowerCase() === 'ltr') return false
  return true
}

/** Puts `spoken` at the cursor (with a space before it when needed) and tells the screen, as typing would. */
export function insertDictated(box: HTMLInputElement | HTMLTextAreaElement, spoken: string): void {
  const text = spoken.trim()
  if (!text) return
  const start = box.selectionStart ?? box.value.length
  const end = box.selectionEnd ?? start
  const before = box.value.slice(0, start)
  const piece = (before && !/\s$/.test(before) ? ' ' : '') + text
  let value = before + piece + box.value.slice(end)
  if (box.maxLength > 0 && value.length > box.maxLength) value = value.slice(0, box.maxLength)
  box.value = value
  const caret = Math.min(before.length + piece.length, value.length)
  box.setSelectionRange(caret, caret)
  box.dispatchEvent(new Event('input', { bubbles: true }))
}

const texts = {
  fa: { start: 'گفتن به‌جای تایپ (میکروفن)', stop: 'پایان گفتن', listening: 'در حال شنیدن… صحبت کنید', denied: 'اجازهٔ استفاده از میکروفن داده نشد.',
    network: 'سرویس تبدیل گفتار به متن مرورگر در دسترس نیست (اینترنت یا دسترسی به سرویس).', none: 'صدایی شنیده نشد.', failed: 'تبدیل گفتار به متن انجام نشد.' },
  en: { start: 'Speak instead of typing (microphone)', stop: 'Stop', listening: 'Listening… speak now', denied: 'The microphone was not allowed.',
    network: 'The browser\'s speech service cannot be reached (internet or access to the service).', none: 'Nothing was heard.', failed: 'Speech could not be turned into text.' },
}

/**
 * Starts the microphone helper for the whole page. `locale` is read each time, so switching the language also switches what is
 * listened for. Returns a function that removes it.
 */
export function installDictation(locale: () => Locale, w: Window = window): () => void {
  const Ctor = recognitionCtor(w)
  if (!Ctor || !w.isSecureContext) return () => {}
  const doc = w.document

  const button = doc.createElement('button')
  button.type = 'button'
  button.className = 'tr-mic'
  button.tabIndex = -1
  button.innerHTML = '<svg viewBox="0 0 20 20" width="16" height="16" aria-hidden="true"><rect x="7" y="2.5" width="6" height="10" rx="3" fill="currentColor"/>'
    + '<path d="M4.5 9.5a5.5 5.5 0 0 0 11 0M10 15v2.5M7 17.5h6" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/></svg>'
  const bubble = doc.createElement('div')
  bubble.className = 'tr-mic-note'
  bubble.setAttribute('role', 'status')
  const style = doc.createElement('style')
  style.textContent = `
.tr-mic { position: fixed; z-index: 40; width: 1.75rem; height: 1.75rem; border: 1px solid #cbd2d9; border-radius: 50%; background: #fff; color: #2563eb;
  display: none; align-items: center; justify-content: center; padding: 0; cursor: pointer; box-shadow: 0 1px 4px rgba(31, 41, 51, .18); }
.tr-mic:hover { background: #e8f0fe; }
.tr-mic.on { background: #c81e1e; border-color: #c81e1e; color: #fff; animation: tr-mic-pulse 1.2s infinite; }
@keyframes tr-mic-pulse { 50% { box-shadow: 0 0 0 6px rgba(200, 30, 30, .18); } }
.tr-mic-note { position: fixed; z-index: 40; display: none; max-width: min(22rem, calc(100vw - 16px)); padding: .35rem .6rem; border-radius: 6px;
  background: #1f2933; color: #fff; font: .8rem Vazirmatn, Tahoma, sans-serif; }`
  doc.head.appendChild(style)
  doc.body.append(button, bubble)

  let target: HTMLInputElement | HTMLTextAreaElement | null = null
  let recognition: Recognition | null = null
  let noteTimer: ReturnType<typeof setTimeout> | undefined

  const t = () => texts[locale()]
  function place() {
    if (!target || !target.isConnected) return hide()
    const r = target.getBoundingClientRect()
    const rtl = w.getComputedStyle(target).direction === 'rtl'
    const size = 28
    // Inside the box, at its end (the left in Persian), so it does not cover the start of the text.
    const left = rtl ? r.left + 4 : r.right - size - 4
    const top = target.tagName === 'TEXTAREA' ? r.top + 4 : r.top + (r.height - size) / 2
    button.style.left = `${Math.round(left)}px`
    button.style.top = `${Math.round(top)}px`
    bubble.style.left = `${Math.round(Math.max(8, Math.min(r.left, w.innerWidth - 8 - bubble.offsetWidth)))}px`
    bubble.style.top = `${Math.round(r.bottom + 4)}px`
  }
  function note(text: string, keep = false) {
    clearTimeout(noteTimer)
    bubble.textContent = text
    bubble.style.display = 'block'
    place()
    if (!keep) noteTimer = setTimeout(() => { bubble.style.display = 'none' }, 4000)
  }
  function show(box: HTMLInputElement | HTMLTextAreaElement) {
    target = box
    button.title = t().start
    button.setAttribute('aria-label', t().start)
    button.style.display = 'flex'
    place()
  }
  function hide() {
    if (recognition) return // keep it while listening
    target = null
    button.style.display = 'none'
    bubble.style.display = 'none'
  }
  function stop() { recognition?.stop() }

  function listen() {
    if (!target) return
    if (recognition) return stop()
    const box = target
    const r = new Ctor()
    r.lang = locale() === 'fa' ? 'fa-IR' : 'en-US'
    r.interimResults = true
    r.continuous = false
    r.onresult = e => {
      let interim = ''
      for (let i = e.resultIndex; i < e.results.length; i++) {
        const res = e.results[i]!
        if (res.isFinal) insertDictated(box, res[0].transcript)
        else interim += res[0].transcript
      }
      if (interim) note(interim, true)
    }
    r.onerror = e => {
      note(e.error === 'not-allowed' || e.error === 'service-not-allowed' ? t().denied
        : e.error === 'network' ? t().network : e.error === 'no-speech' ? t().none : e.error === 'aborted' ? '' : t().failed)
      if (e.error === 'aborted') bubble.style.display = 'none'
    }
    r.onend = () => {
      recognition = null
      button.classList.remove('on')
      button.title = t().start
      if (bubble.textContent === t().listening || !bubble.textContent) bubble.style.display = 'none'
      box.focus()
    }
    recognition = r
    button.classList.add('on')
    button.title = t().stop
    note(t().listening, true)
    try { r.start() } catch { recognition = null; button.classList.remove('on'); note(t().failed) }
  }

  // Pressing the button must not take the cursor out of the box.
  const onPress = (e: Event) => { e.preventDefault(); listen() }
  button.addEventListener('mousedown', e => e.preventDefault())
  button.addEventListener('click', onPress)
  const onFocusIn = (e: FocusEvent) => { const el = e.target as Element; if (acceptsDictation(el)) show(el); else if (el !== button) hide() }
  const onFocusOut = (e: FocusEvent) => { if (e.relatedTarget !== button && !recognition) setTimeout(() => { if (doc.activeElement !== target) hide() }, 0) }
  const onMove = () => { if (target) place() }
  doc.addEventListener('focusin', onFocusIn)
  doc.addEventListener('focusout', onFocusOut)
  w.addEventListener('scroll', onMove, true)
  w.addEventListener('resize', onMove)

  return () => {
    recognition?.abort()
    doc.removeEventListener('focusin', onFocusIn)
    doc.removeEventListener('focusout', onFocusOut)
    w.removeEventListener('scroll', onMove, true)
    w.removeEventListener('resize', onMove)
    button.remove(); bubble.remove(); style.remove()
  }
}
