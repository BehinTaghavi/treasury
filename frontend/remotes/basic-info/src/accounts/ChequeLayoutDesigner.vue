<script setup lang="ts">
/**
 * «طراحی محل فیلدها»: the layout screen of a cheque type (docs/domain/cheque-printing.md, section 3; owner's answers to Q12–Q14, 1 Dec 2026).
 * The scan of the cheque is shown at its real size behind a box for every value; boxes are dragged and resized with the mouse or a finger,
 * moved by 0.5 mm with the arrow keys (5 mm with Shift), and their size, font, bold and alignment are typed beside the cheque. Sample
 * values show how a long name or amount fits. The cheque's own size is typed in millimetres, measured with a ruler on a real cheque.
 * «چاپ آزمایشی» prints the sample values (without the scan) on a page of the cheque's size, to lay over a real cheque in the HP printer's
 * envelope feeder (Q16). Positions are millimetres from the cheque's top-right corner and never screen pixels.
 */
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import {
  chequeAmountDigits, chequeAmountInEnglish, chequeAmountInWords, chequeDateDigits, chequeDateInWords, chequeFieldNames, chequeGregorianDate,
  createApi, fieldsToAdd, moveBox, newBox, resizeBox, sayadLayout, translate, type ChequeFieldKey, type ChequeLayout, type ChequeUnit, type Locale,
} from '@treasury/ui-kit'
import ChequeSheet from '@treasury/ui-kit/ChequeSheet.vue'

const props = withDefaults(defineProps<{
  apiBase?: string; locale?: Locale; token?: () => string | undefined
  format: { id: string; version: number; layout?: ChequeLayout | null }
  title: string
  scanUrl?: string | null
}>(), { apiBase: '', locale: 'fa', token: undefined, scanUrl: null })
const emit = defineEmits<{ saved: []; close: [] }>()
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)

const copy = (l: ChequeLayout): ChequeLayout => JSON.parse(JSON.stringify(l))
const layout = ref<ChequeLayout>(copy(props.format.layout ?? sayadLayout))
const selected = ref<number | null>(null)
const showScan = ref(true)
const unit = ref<ChequeUnit>('Rial')
const message = ref<{ kind: 'ok' | 'error'; text: string } | null>(null)
const busy = ref(false)
const changed = ref(false)
watch(layout, () => { changed.value = true }, { deep: true })

/** Sample values (owner's sample: a cheque of 663 million Rial due on 30 Bahman 1405). */
const sample = { date: '1405/11/30', amount: 663_000_000, payee: 'شرکت نمونه بازرگانی پارس', nationalId: '10101010103', purpose: 'خرید مواد اولیه طبق فاکتور ۱۲۳۴',
  account: 'IR46 0120 0000 0000 0312 3456 789', fixed: 'غیرقابل انتقال به غیر' }
const valueOf = (field: ChequeFieldKey, text?: string | null): string => ({
  DateDigits: chequeDateDigits(sample.date), DateInWords: chequeDateInWords(sample.date), AmountInWords: chequeAmountInWords(sample.amount, unit.value),
  Payee: sample.payee, PayeeNationalId: sample.nationalId.replace(/\d/g, d => '۰۱۲۳۴۵۶۷۸۹'[Number(d)]!), AmountDigits: chequeAmountDigits(sample.amount, unit.value),
  Purpose: `بابت ${sample.purpose}`, PayeeAccount: sample.account, FixedTexts: sample.fixed, GregorianDate: chequeGregorianDate(sample.date),
  AmountInEnglish: chequeAmountInEnglish(12_500, 'US dollars'), FreeText: text ?? '',
} as Record<ChequeFieldKey, string>)[field]
const values = computed(() => layout.value.fields.map(f => valueOf(f.field, f.text)))
const box = computed(() => (selected.value === null ? null : layout.value.fields[selected.value] ?? null))
const addable = computed(() => fieldsToAdd(layout.value).map(k => ({ value: k, label: fa.value ? chequeFieldNames[k][0] : chequeFieldNames[k][1] })))
const toAdd = ref<ChequeFieldKey | ''>('')
function add() {
  if (!toAdd.value) return
  layout.value.fields.push(newBox(toAdd.value))
  selected.value = layout.value.fields.length - 1
  toAdd.value = ''
}
function remove() {
  if (selected.value === null) return
  layout.value.fields.splice(selected.value, 1)
  selected.value = null
}

// ---- the cheque at its real size, scaled to the width of the screen ----
const PX_PER_MM = 96 / 25.4
const frame = ref<HTMLElement | null>(null)
const frameWidth = ref(800)
const scale = computed(() => Math.min(1.6, frameWidth.value / (layout.value.widthMm * PX_PER_MM)))
const stageStyle = computed(() => ({ width: `${layout.value.widthMm * PX_PER_MM * scale.value}px`, height: `${layout.value.heightMm * PX_PER_MM * scale.value}px` }))
let observer: ResizeObserver | undefined
onMounted(() => {
  if (frame.value) {
    observer = new ResizeObserver(e => { frameWidth.value = e[0]!.contentRect.width })
    observer.observe(frame.value)
  }
})
onBeforeUnmount(() => observer?.disconnect())

// ---- dragging and resizing (pointer events: mouse, pen and finger) ----
let drag: { index: number; mode: 'move' | 'resize'; x: number; y: number; start: ChequeLayout['fields'][number] } | null = null
function start(index: number, e: PointerEvent, mode: 'move' | 'resize') {
  selected.value = index
  drag = { index, mode, x: e.clientX, y: e.clientY, start: { ...layout.value.fields[index]! } }
  ;(e.target as HTMLElement).setPointerCapture?.(e.pointerId)
  e.preventDefault()
}
function onMove(e: PointerEvent) {
  if (!drag) return
  const perMm = PX_PER_MM * scale.value
  // The cheque reads right to left: a box moved to the right comes nearer its right edge (x falls).
  const dx = -(e.clientX - drag.x) / perMm
  const dy = (e.clientY - drag.y) / perMm
  layout.value.fields[drag.index] = drag.mode === 'move' ? moveBox(drag.start, dx, dy, layout.value) : resizeBox(drag.start, dx, dy, layout.value)
}
function onUp() { drag = null }
function onKey(e: KeyboardEvent) {
  if (selected.value === null || (e.target as HTMLElement).closest('input, select, textarea')) return
  const step = e.shiftKey ? 5 : 0.5
  const d = { ArrowLeft: [step, 0], ArrowRight: [-step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] }[e.key] as [number, number] | undefined
  if (d) {
    e.preventDefault()
    layout.value.fields[selected.value] = moveBox(layout.value.fields[selected.value]!, d[0], d[1], layout.value)
  } else if (e.key === 'Delete') remove()
}

async function save() {
  busy.value = true
  const r = await api.put<string>(`/api/cashflow/cheque-formats/${props.format.id}/layout`, { layout: layout.value, version: props.format.version })
  busy.value = false
  if (!r.ok) { message.value = { kind: 'error', text: translate(r.code, props.locale) }; return }
  changed.value = false
  message.value = { kind: 'ok', text: t('طرح چک ذخیره شد.', 'Layout saved.') }
  emit('saved')
}
function useSayad() {
  if (!window.confirm(t('همهٔ کادرها به طرح پیش‌فرض چک صیادی برگردد؟', 'Put every box back to the standard Sayad layout?'))) return
  layout.value = copy(sayadLayout)
  selected.value = null
}

/** Test print: the sample values on a page of the cheque's size (without the scan), with the edge drawn when asked. */
const printing = ref(false)
const printOutline = ref(true)
async function testPrint() {
  printing.value = true
  const page = document.createElement('style')
  page.textContent = `@page { size: ${layout.value.widthMm}mm ${layout.value.heightMm}mm; margin: 0; }`
  document.head.appendChild(page)
  await nextTick()
  window.print()
  page.remove()
  printing.value = false
}
</script>

<template>
  <section class="tr-designer" tabindex="0" @keydown="onKey" @pointermove="onMove" @pointerup="onUp" @pointercancel="onUp">
    <header class="bar">
      <h4>{{ t('طراحی محل فیلدها', 'Field layout') }} – {{ title }}</h4>
      <span class="tr-actions">
        <button type="button" :disabled="busy" @click="save">{{ t('ذخیرهٔ طرح', 'Save layout') }}</button>
        <button type="button" class="tr-secondary" @click="testPrint">{{ t('چاپ آزمایشی', 'Test print') }}</button>
        <button type="button" class="tr-link" @click="emit('close')">{{ changed ? t('بستن بدون ذخیره', 'Close without saving') : t('بستن', 'Close') }}</button>
      </span>
    </header>
    <p v-if="message" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>
    <div class="tools">
      <label>{{ t('عرض چک (میلی‌متر)', 'Cheque width (mm)') }}<input v-model.number="layout.widthMm" type="number" min="100" max="250" step="0.5" dir="ltr" /></label>
      <label>{{ t('ارتفاع چک (میلی‌متر)', 'Cheque height (mm)') }}<input v-model.number="layout.heightMm" type="number" min="50" max="120" step="0.5" dir="ltr" /></label>
      <label>{{ t('مبلغ به', 'Amount in') }}
        <select v-model="unit"><option value="Rial">{{ t('ریال', 'Rial') }}</option><option value="Toman">{{ t('تومان', 'Toman') }}</option></select>
      </label>
      <label class="tr-check"><input v-model="showScan" type="checkbox" /> {{ t('نمایش تصویر چک', 'Show the scan') }}</label>
      <label>{{ t('افزودن کادر', 'Add a box') }}
        <span class="row">
          <select v-model="toAdd"><option value="">{{ t('— فیلد —', '— field —') }}</option><option v-for="a in addable" :key="a.value" :value="a.value">{{ a.label }}</option></select>
          <button type="button" class="tr-secondary" :disabled="!toAdd" @click="add">{{ t('افزودن', 'Add') }}</button>
        </span>
      </label>
      <button type="button" class="tr-link" @click="useSayad">{{ t('طرح پیش‌فرض چک صیادی', 'Standard Sayad layout') }}</button>
    </div>
    <p class="muted small">{{ t('کادرها را با ماوس یا انگشت بکشید؛ مربع آبی گوشهٔ کادر اندازهٔ آن را تغییر می‌دهد؛ کلیدهای جهت‌نما کادر انتخاب‌شده را ۰٫۵ میلی‌متر (با Shift ۵ میلی‌متر) جابه‌جا می‌کنند. مقدارها نمونه‌اند.',
      'Drag the boxes with the mouse or a finger; the blue square at a box\'s corner resizes it; the arrow keys move the chosen box by 0.5 mm (5 mm with Shift). The values are samples.') }}</p>

    <div class="work">
      <div ref="frame" class="frame">
        <div class="stage" :style="stageStyle">
          <div class="scaled" :style="{ transform: `scale(${scale})` }">
            <ChequeSheet :layout="layout" :values="values" :scan-url="scanUrl" :show-scan="showScan" outline editable :selected="selected"
                         @pick="(i, e) => start(i, e, 'move')" @resize="(i, e) => start(i, e, 'resize')" />
          </div>
        </div>
      </div>
      <aside class="props">
        <template v-if="box">
          <strong>{{ fa ? chequeFieldNames[box.field][0] : chequeFieldNames[box.field][1] }}</strong>
          <label v-if="box.field === 'FreeText'" class="wide">{{ t('متن', 'Text') }}<input v-model="box.text" maxlength="100" /></label>
          <label>{{ t('از راست (میلی‌متر)', 'From the right (mm)') }}<input v-model.number="box.x" type="number" step="0.5" min="0" dir="ltr" /></label>
          <label>{{ t('از بالا (میلی‌متر)', 'From the top (mm)') }}<input v-model.number="box.y" type="number" step="0.5" min="0" dir="ltr" /></label>
          <label>{{ t('عرض', 'Width') }}<input v-model.number="box.width" type="number" step="0.5" min="2" dir="ltr" /></label>
          <label>{{ t('ارتفاع', 'Height') }}<input v-model.number="box.height" type="number" step="0.5" min="2" dir="ltr" /></label>
          <label>{{ t('اندازهٔ قلم', 'Font size') }}<input v-model.number="box.fontSize" type="number" step="0.5" min="6" max="28" dir="ltr" /></label>
          <label>{{ t('تراز', 'Alignment') }}
            <select v-model="box.align"><option value="Right">{{ t('راست', 'Right') }}</option><option value="Center">{{ t('وسط', 'Centre') }}</option><option value="Left">{{ t('چپ', 'Left') }}</option></select>
          </label>
          <label class="tr-check"><input v-model="box.bold" type="checkbox" /> {{ t('پررنگ', 'Bold') }}</label>
          <button type="button" class="tr-link danger" @click="remove">{{ t('حذف کادر (Delete)', 'Remove box (Delete)') }}</button>
        </template>
        <p v-else class="muted small">{{ t('روی یک کادر بزنید تا مشخصات آن اینجا بیاید.', 'Pick a box to see its details here.') }}</p>
      </aside>
    </div>

    <label class="tr-check small">
      <input v-model="printOutline" type="checkbox" /> {{ t('در چاپ آزمایشی لبهٔ چک و کادرها هم چاپ شود (روی کاغذ سفید)', 'Print the cheque\'s edge and the boxes in the test print (on plain paper)') }}
    </label>
    <Teleport to="body">
      <div v-if="printing" class="tr-print-root tr-cheque-print"><ChequeSheet :layout="layout" :values="values" :show-scan="false" :outline="printOutline" /></div>
    </Teleport>
  </section>
</template>

<style scoped src="../organization/organization.css"></style>
<style scoped>
.tr-designer { border: 1px solid #bfd3f5; border-radius: 10px; padding: .75rem; margin-top: 1rem; background: #f8fbff; outline: none; }
.bar { display: flex; flex-wrap: wrap; gap: .5rem; justify-content: space-between; align-items: center; }
.bar h4 { margin: 0; }
.tools { display: flex; flex-wrap: wrap; gap: .5rem 1rem; align-items: end; margin: .5rem 0; }
.tools label { display: flex; flex-direction: column; gap: .2rem; font-size: .82rem; }
.tools input[type=number] { width: 7rem; }
.row { display: flex; gap: .3rem; }
.work { display: grid; grid-template-columns: minmax(0, 1fr) 15rem; gap: .75rem; align-items: start; }
.frame { min-width: 0; overflow: hidden; }
.stage { position: relative; }
.scaled { transform-origin: top right; position: absolute; top: 0; right: 0; }
.props { display: grid; gap: .4rem; background: #fff; border: 1px solid #e4e7eb; border-radius: 8px; padding: .6rem; }
.props label { display: flex; flex-direction: column; gap: .2rem; font-size: .8rem; }
.props input[type=number] { width: 100%; }
@media (max-width: 900px) { .work { grid-template-columns: minmax(0, 1fr); } }
</style>

<!-- Not scoped: while the browser prints, only the cheque is printed, at its real size (the page size is set when printing). -->
<style>
.tr-cheque-print { display: none; }
@media print {
  body > *:not(.tr-cheque-print) { display: none !important; }
  .tr-cheque-print { display: block !important; }
}
</style>
