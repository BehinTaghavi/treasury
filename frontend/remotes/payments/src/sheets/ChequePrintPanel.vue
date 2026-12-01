<script setup lang="ts">
/**
 * «پیش‌نمایش و چاپ چک» (cheque printing, step 3; owner's answers to Q12–Q18, 1 Dec 2026). The cheque is shown with its values on the scan
 * of its type, at the layout set on «طراحی محل فیلدها»; «چاپ چک» records the print with the user and the time (Q17) and prints the values
 * only (no scan) on a page of the cheque's size, for the HP printer's envelope feeder (Q16). A second print needs its reason; a spoiled
 * sheet is voided instead (step 4).
 * The printer setting («تنظیم چاپگر این رایانه»): how far the whole print is moved right and down, in millimetres, measured once with a
 * test print over a real cheque. It belongs to the computer the printer is attached to, so it is kept in this browser.
 * Step 4 («برگ چک خراب چاپ شد»; owner's answer to Q17): the spoiled sheet is voided with its reason and the scan of the sheet stamped
 * «باطل شد»; the cheque moves to the next sheet of its book (or a typed one) and is printed there. The new sheet has its own Sayad number,
 * so «ثبت صیادی شد» is ticked again for it. The voided sheets stay listed with their scans.
 */
import { computed, nextTick, onBeforeUnmount, onMounted, ref } from 'vue'
import { chequeValues, createApi, formatAmount, formatJalaliDateTime, translate, type ChequeLayout, type Locale } from '@treasury/ui-kit'
import ChequeSheet from '@treasury/ui-kit/ChequeSheet.vue'

interface PrintView { id: string; sequence: number; formatId: string | null; printedBy: string; printedAt: string; reason: string | null }
interface PrintData {
  instrumentId: string; kind: string; number: string | null; state: string; dueDate: string | null; amount: number; currency: string; payeeName: string
  payeeNationalId: string | null; payeeSheba: string | null; purpose: string; texts: string[]; unit: 'Rial' | 'Toman'; formatId: string | null; hasScan: boolean
  layout: ChequeLayout; prints: PrintView[]
  voids?: { id: string; voidedNumber: string; newNumber: string; reason: string; fileName: string; voidedBy: string; voidedAt: string }[] | null
  printsOnVoidedSheets?: number
}

const props = withDefaults(defineProps<{ instrumentId: string; apiBase?: string; locale?: Locale; token?: () => string | undefined }>(),
  { apiBase: '', locale: 'fa', token: undefined })
const emit = defineEmits<{ close: []; printed: [] }>()
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)

const data = ref<PrintData | null>(null)
const scanUrl = ref<string | null>(null)
const showScan = ref(true)
const reason = ref('')
const busy = ref(false)
const message = ref<{ kind: 'ok' | 'error'; text: string } | null>(null)
const values = computed(() => (data.value
  ? chequeValues(data.value.layout, { dueDate: data.value.dueDate, amount: data.value.amount, currency: data.value.currency, unit: data.value.unit,
    payee: data.value.payeeName, nationalId: data.value.payeeNationalId, purpose: data.value.purpose, sheba: data.value.payeeSheba, texts: data.value.texts })
  : []))
/** A print on the cheque's present sheet already (prints on voided sheets do not count). */
const printedBefore = computed(() => (data.value?.prints.length ?? 0) > (data.value?.printsOnVoidedSheets ?? 0))

// ---- step 4: the spoiled sheet ----
const voiding = ref(false)
const voidReason = ref('')
const voidSheet = ref('')
const voidFile = ref<File | null>(null)
function headers(): Record<string, string> {
  const h: Record<string, string> = { 'Idempotency-Key': crypto.randomUUID() }
  const token = props.token?.()
  if (token) h.Authorization = `Bearer ${token}`
  return h
}
async function voidSpoiled() {
  if (!data.value || busy.value) return
  if (!voidReason.value.trim()) { message.value = { kind: 'error', text: translate('ChequeSheet.VoidReasonRequired', props.locale) }; return }
  if (!voidFile.value) { message.value = { kind: 'error', text: translate('ChequeSheet.ScanRequired', props.locale) }; return }
  const body = new FormData()
  body.append('file', voidFile.value)
  body.append('reason', voidReason.value.trim())
  const typed = voidSheet.value.replace(/[۰-۹]/g, d => String('۰۱۲۳۴۵۶۷۸۹'.indexOf(d))).trim()
  if (typed) body.append('sheetNumber', typed)
  busy.value = true
  const res = await fetch(`${props.apiBase}/api/cashflow/instruments/${props.instrumentId}/void-sheet`, { method: 'POST', headers: headers(), body })
  busy.value = false
  if (!res.ok) {
    const problem = await res.json().catch(() => ({}))
    message.value = { kind: 'error', text: translate((problem as { code?: string }).code ?? 'Network.Error', props.locale) }
    return
  }
  const newNumber = await res.json().catch(() => '')
  const old = data.value.number
  message.value = { kind: 'ok', text: t(`برگ ${old} باطل شد و تصویر آن بایگانی شد؛ چک به برگ ${newNumber} منتقل شد. برگ جدید شمارهٔ صیادی خودش را دارد: «ثبت صیادی شد» را برای آن دوباره تیک بزنید و سپس چک را چاپ کنید.`,
    `Sheet ${old} is voided and its scan archived; the cheque moved to sheet ${newNumber}. The new sheet has its own Sayad number: tick «recorded in Sayad» again, then print.`) }
  voiding.value = false
  voidReason.value = ''; voidSheet.value = ''; voidFile.value = null
  await load()
  emit('printed')
}
async function openScan(id: string) {
  const h = headers()
  delete h['Idempotency-Key']
  const res = await fetch(`${props.apiBase}/api/cashflow/instruments/${props.instrumentId}/voided-sheets/${id}/scan`, { headers: h })
  if (res.ok) window.open(URL.createObjectURL(await res.blob()), '_blank')
}

// ---- the printer setting of this computer (owner's answer to Q16: calibrated once per printer) ----
const KEY = 'treasury.chequePrinter'
const offset = ref({ right: 0, down: 0 })
function loadOffset() {
  try { const o = JSON.parse(localStorage.getItem(KEY) ?? '{}'); offset.value = { right: Number(o.right) || 0, down: Number(o.down) || 0 } } catch { /* private window */ }
}
function saveOffset() {
  try { localStorage.setItem(KEY, JSON.stringify(offset.value)) } catch { /* private window: kept until the page closes */ }
}

// ---- preview at the width of the screen ----
const PX_PER_MM = 96 / 25.4
const frame = ref<HTMLElement | null>(null)
const frameWidth = ref(700)
const scale = computed(() => (data.value ? Math.min(1.3, frameWidth.value / (data.value.layout.widthMm * PX_PER_MM)) : 1))
let observer: ResizeObserver | undefined

async function load() {
  const r = await api.get<PrintData>(`/api/cashflow/instruments/${props.instrumentId}/print-data`)
  if (!r.ok) { message.value = { kind: 'error', text: translate(r.code, props.locale) }; return }
  data.value = r.value
  if (r.value.formatId && r.value.hasScan && !scanUrl.value) {
    const h: Record<string, string> = {}
    const token = props.token?.()
    if (token) h.Authorization = `Bearer ${token}`
    const res = await fetch(`${props.apiBase}/api/cashflow/cheque-formats/${r.value.formatId}/image`, { headers: h })
    if (res.ok) scanUrl.value = URL.createObjectURL(await res.blob())
  }
}

const printing = ref(false)
async function print() {
  if (!data.value || busy.value) return
  if (printedBefore.value && !reason.value.trim()) { message.value = { kind: 'error', text: translate('ChequePrint.ReasonRequired', props.locale) }; return }
  busy.value = true
  // Recorded first (Q17): the print is in the log even if the browser's print window is then closed.
  const r = await api.post<number>(`/api/cashflow/instruments/${props.instrumentId}/prints`, { reason: reason.value.trim() || null })
  busy.value = false
  if (!r.ok) { message.value = { kind: 'error', text: translate(r.code, props.locale) }; return }
  saveOffset()
  printing.value = true
  const page = document.createElement('style')
  page.textContent = `@page { size: ${data.value.layout.widthMm}mm ${data.value.layout.heightMm}mm; margin: 0; }`
  document.head.appendChild(page)
  await nextTick()
  window.print()
  page.remove()
  printing.value = false
  reason.value = ''
  message.value = { kind: 'ok', text: t(`چاپ شمارهٔ ${r.value.toLocaleString('fa-IR')} این چک ثبت شد. اگر برگ چک خراب چاپ شد، آن را ابطال کنید.`,
    `Print no. ${r.value} of this cheque is recorded. If the sheet was spoiled, void it.`) }
  await load()
  emit('printed')
}

onMounted(async () => {
  loadOffset()
  await load()
  await nextTick()
  if (frame.value) { observer = new ResizeObserver(e => { frameWidth.value = e[0]!.contentRect.width }); observer.observe(frame.value) }
})
onBeforeUnmount(() => { observer?.disconnect(); if (scanUrl.value) URL.revokeObjectURL(scanUrl.value) })
</script>

<template>
  <section class="tr-print-panel">
    <header class="bar">
      <h4>{{ t('پیش‌نمایش و چاپ چک', 'Preview and print the cheque') }} <span v-if="data" class="num">{{ data.number }}</span></h4>
      <button type="button" class="tr-link" @click="emit('close')">{{ t('بستن', 'Close') }}</button>
    </header>
    <p v-if="message" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>
    <template v-if="data">
      <p class="muted small">
        {{ data.payeeName }} – {{ formatAmount(data.amount, locale) }} {{ data.currency === 'IRR' ? (data.unit === 'Toman' ? t('(چاپ به تومان)', '(printed in Toman)') : '') : data.currency }}
        <template v-if="!data.formatId"> – {{ t('برای این حساب نوع چکی تعریف نشده؛ طرح پیش‌فرض چک صیادی به کار می‌رود.', 'No cheque type for this account; the standard Sayad layout is used.') }}</template>
      </p>
      <div ref="frame" class="frame">
        <div class="stage" :style="{ width: `${data.layout.widthMm * PX_PER_MM * scale}px`, height: `${data.layout.heightMm * PX_PER_MM * scale}px` }">
          <div class="scaled" :style="{ transform: `scale(${scale})` }">
            <ChequeSheet :layout="data.layout" :values="values" :scan-url="scanUrl" :show-scan="showScan" />
          </div>
        </div>
      </div>
      <div class="tools">
        <label class="tr-check"><input v-model="showScan" type="checkbox" /> {{ t('نمایش تصویر چک (فقط در پیش‌نمایش)', 'Show the scan (preview only)') }}</label>
        <fieldset class="printer">
          <legend>{{ t('تنظیم چاپگر این رایانه (میلی‌متر)', "This computer's printer setting (mm)") }}</legend>
          <label>{{ t('جابه‌جایی به راست', 'Move right') }}<input v-model.number="offset.right" type="number" step="0.5" dir="ltr" /></label>
          <label>{{ t('جابه‌جایی به پایین', 'Move down') }}<input v-model.number="offset.down" type="number" step="0.5" dir="ltr" /></label>
          <small class="muted">{{ t('یک بار با «چاپ آزمایشی» در صفحهٔ طراحی روی یک چک واقعی اندازه بگیرید؛ عدد منفی به چپ یا بالا می‌برد.', 'Measure once with the layout screen\'s test print over a real cheque; a negative number moves left or up.') }}</small>
        </fieldset>
      </div>
      <label v-if="printedBefore" class="reason">{{ t('دلیل چاپ دوباره', 'Reason for printing again') }}
        <input v-model="reason" maxlength="300" :placeholder="t('مثلاً: پنجرهٔ چاپ بسته شد و چیزی چاپ نشد', 'e.g. the print window was closed and nothing printed')" />
      </label>
      <div class="tr-buttons">
        <button type="button" :disabled="busy || data.state !== 'Issued'" @click="print">{{ printedBefore ? t('چاپ دوباره', 'Print again') : t('چاپ چک', 'Print the cheque') }}</button>
        <span v-if="data.state !== 'Issued'" class="muted small">{{ translate('ChequePrint.NotPrintable', locale) }}</span>
      </div>
      <!-- Step 4 (owner's answer to Q17): a spoiled sheet is voided, stamped «باطل شد», scanned and archived with the reason. -->
      <div v-if="data.state === 'Issued'" class="void">
        <button v-if="!voiding" type="button" class="tr-link danger" @click="voiding = true">{{ t('برگ چک خراب چاپ شد؟ ابطال برگ و انتقال چک به برگ بعدی', 'Sheet spoiled? Void it and move the cheque to the next sheet') }}</button>
        <fieldset v-else class="void-form">
          <legend>{{ t(`ابطال برگ ${data.number ?? ''}`, `Void sheet ${data.number ?? ''}`) }}</legend>
          <p class="muted small">{{ t('روی برگ خراب مهر «باطل شد» بزنید، آن را اسکن کنید و اینجا پیوست کنید. چک با همان مبلغ و سررسید به برگ بعدی دسته‌چک منتقل می‌شود.',
            'Stamp the spoiled sheet «باطل شد», scan it and attach the scan here. The cheque keeps its amount and due date and moves to the next sheet of the book.') }}</p>
          <label>{{ t('دلیل ابطال', 'Reason') }}<input v-model="voidReason" maxlength="300" :placeholder="t('مثلاً: کاغذ در چاپگر گیر کرد', 'e.g. the paper jammed in the printer')" /></label>
          <label>{{ t('تصویر اسکن برگ با مهر «باطل شد» (PDF، JPG یا PNG، حداکثر ۵ مگابایت)', 'Scan of the stamped sheet (PDF, JPG or PNG, up to 5 MB)') }}
            <input type="file" accept="application/pdf,image/jpeg,image/png" @change="voidFile = ($event.target as HTMLInputElement).files?.[0] ?? null" /></label>
          <label>{{ t('شمارهٔ برگ جدید (خالی: برگ بعدی دسته‌چک)', 'New sheet number (empty: the book\'s next sheet)') }}<input v-model="voidSheet" dir="ltr" inputmode="numeric" /></label>
          <div class="tr-buttons">
            <button type="button" class="danger" :disabled="busy" @click="voidSpoiled">{{ t('ابطال برگ و انتقال چک', 'Void the sheet and move the cheque') }}</button>
            <button type="button" class="tr-link" @click="voiding = false">{{ t('انصراف', 'Back') }}</button>
          </div>
        </fieldset>
      </div>
      <div v-if="data.voids?.length" class="log">
        <strong class="small">{{ t('برگ‌های باطل‌شدهٔ این چک', 'Voided sheets of this cheque') }}</strong>
        <ul>
          <li v-for="v in data.voids" :key="v.id" class="small">
            <span class="num">{{ v.voidedNumber }}</span> → <span class="num">{{ v.newNumber }}</span> – {{ formatJalaliDateTime(v.voidedAt, locale) }} – {{ v.voidedBy }} – {{ v.reason }}
            <button type="button" class="tr-link" @click="openScan(v.id)">{{ t('تصویر برگ باطل‌شده', 'Scan of the voided sheet') }}</button>
          </li>
        </ul>
      </div>
      <div v-if="data.prints.length" class="log">
        <strong class="small">{{ t('چاپ‌های این چک', 'Prints of this cheque') }}</strong>
        <ul>
          <li v-for="p in data.prints" :key="p.id" class="small">
            <span class="num">{{ p.sequence.toLocaleString(fa ? 'fa-IR' : 'en-US') }}</span> – {{ formatJalaliDateTime(p.printedAt, locale) }} – {{ p.printedBy }}<template v-if="p.reason"> – {{ p.reason }}</template>
          </li>
        </ul>
      </div>
    </template>
    <Teleport to="body">
      <div v-if="printing && data" class="tr-cheque-print">
        <div :style="{ transform: `translate(${offset.right}mm, ${offset.down}mm)` }">
          <ChequeSheet :layout="data.layout" :values="values" :show-scan="false" />
        </div>
      </div>
    </Teleport>
  </section>
</template>

<style scoped src="@treasury/cashflow-ui/forms.css"></style>
<style scoped>
.tr-print-panel { border: 1px solid #bfd3f5; border-radius: 10px; padding: .75rem; margin: .5rem 0; background: #f8fbff; }
.bar { display: flex; justify-content: space-between; align-items: center; gap: .5rem; }
.bar h4 { margin: 0; }
.frame { min-width: 0; overflow: hidden; margin: .5rem 0; }
.stage { position: relative; }
.scaled { transform-origin: top right; position: absolute; top: 0; right: 0; }
.tools { display: flex; flex-wrap: wrap; gap: .5rem 1rem; align-items: end; }
.printer { display: flex; flex-wrap: wrap; gap: .4rem .75rem; align-items: end; border: 1px solid #e4e7eb; border-radius: 8px; padding: .4rem .6rem; }
.printer label { display: flex; flex-direction: column; font-size: .8rem; }
.printer input { width: 6rem; }
.reason { display: flex; flex-direction: column; font-size: .85rem; margin: .5rem 0; max-width: 32rem; }
.log ul { margin: .25rem 0 0; padding-inline-start: 1.2rem; }
.void { margin: .6rem 0; }
.void-form { display: grid; gap: .4rem; border: 1px solid #f5c2c0; border-radius: 8px; padding: .6rem; background: #fff8f7; }
.void-form label { display: flex; flex-direction: column; font-size: .82rem; gap: .2rem; }
.void-form button.danger { background: #b42318; border-color: #b42318; }
</style>

<!-- Not scoped: while the browser prints, only the cheque is printed, at its real size. -->
<style>
.tr-cheque-print { display: none; }
@media print {
  body > *:not(.tr-cheque-print) { display: none !important; }
  .tr-cheque-print { display: block !important; }
}
</style>
