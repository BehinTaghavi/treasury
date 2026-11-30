<script setup lang="ts">
/**
 * «پرداخت سفته»: promissory notes the company issues to pay an approved request — the reverse of the note receipt (owner's form «فرم دریافت
 * سفته», 16 Nov 2026). The company is the issuer and obligor, the request's beneficiary the beneficiary of the notes; the person who takes
 * them signs the printed sheet. A request for a guarantee note («سفته تضمینی») is paid with guarantee notes (off the balance sheet), the
 * others with ordinary notes («اسناد پرداختنی»). As on the receipt: one kind of document and one kind of due date for the whole sheet
 * («معین» / «عندالمطالبه»), «ثبت سفتهٔ بعدی» copies the last note with the next number, every item of article 308 is ticked for each note
 * before saving, «موضوع تعهد» and the terms of return are for a guarantee only, and the authorised signatories follow the signature rule
 * of «برگ پرداخت سفته». The notes are handed over with the sheet.
 * Each note comes from a batch of «دفتر سفته‌های سفید» (owner's answer to QE10, 29 Nov 2026): the form offers the batch's next unused note and
 * warns when the amount is above the ceiling printed on it; «بدون دفتر» is for a note bought before the register.
 */
import VoiceInput from '@treasury/ui-kit/VoiceInput.vue'
import { computed, nextTick, onMounted, reactive, ref, watch } from 'vue'
import { amountInWords, COMPANY_PATH, createApi, formatAmount, normaliseJalali, parseAmount, todayJalali, toLatinDigits, translate, type CompanyProfile, type Locale } from '@treasury/ui-kit'
import AmountInput from '@treasury/ui-kit/AmountInput.vue'
import { useLookups } from '@treasury/cashflow-ui/lookups'
import VoucherTable, { type Voucher } from '@treasury/cashflow-ui/VoucherTable.vue'
import { attachmentNames, checkNames, formNames, maturityNames, type NoteAttachments, type NoteChecks } from '@treasury/cashflow-ui/notes'
import RequestPicker from './RequestPicker.vue'
import SignerPicker from './SignerPicker.vue'
import PaymentPrint from './PaymentPrint.vue'
import { guaranteeReturnText, isGuarantee, noteHandOverText, remainingOf, useApproved, type PaymentSheet } from './payments'

interface Line { key: number; bookId: string; number: string; dueDate: string; amount: string; checks: NoteChecks }
interface BlankBatch { id: string; firstSerial: number; lastSerial: number; serialDigits: number; firstText: string; lastText: string; ceiling: number
  isActive: boolean; remaining: number; sheets: { serial: number }[] }

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; fiscalYear?: number; requestId?: string }>(),
  { apiBase: '', locale: 'fa', token: undefined, fiscalYear: undefined, requestId: '' })
const emit = defineEmits<{ saved: [id: string] }>()
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const money = (n: number) => formatAmount(n, props.locale)
const num = (n: number) => (fa.value ? n.toLocaleString('fa-IR', { useGrouping: false }) : String(n))
const pick = (m: Record<string, [string, string]>, k: string) => (fa.value ? m[k]![0] : m[k]![1])
const L = useLookups(api)
const A = useApproved(api)
const year = computed(() => props.fiscalYear ?? Number(todayJalali().slice(0, 4)))
const company = ref<CompanyProfile | null>(null)

const requestId = ref(props.requestId)
const request = computed(() => A.approved.value.find(r => r.id === requestId.value) ?? null)
const guarantee = computed(() => !!request.value && isGuarantee(request.value.method))
const date = ref(todayJalali())
const note = ref('')
const signerIds = ref<string[]>([])
const noAttachments = (): NoteAttachments => ({ noteImage: false, contract: false, representation: false, other: false })
const terms = reactive({ form: 'Paper', maturity: 'Fixed', commitmentSubject: '', returnTerms: '', receivedBy: '', receiverNationalCode: '', receiverPhone: '', attachments: noAttachments() })
const onDemand = computed(() => terms.maturity === 'OnDemand')
const notAsked = (k: keyof NoteChecks) => k === 'paymentDate' && onDemand.value
const refTitle = (id: string | null | undefined) => L.references.value.find(r => r.id === id)?.name ?? ''
const group = computed(() => L.groups.value.find(g => g.id === request.value?.purposeGroupId))
const department = (id: string | null) => L.departments.value.find(d => d.id === id)?.name ?? ''

// ---- the notes ----
let nextKey = 1
const noChecks = (): NoteChecks => ({ signature: false, date: false, amountInWords: false, payee: false, paymentDate: false })
const batches = ref<BlankBatch[]>([])
const usable = computed(() => batches.value.filter(b => b.isActive && b.remaining > 0))
const batchOf = (id: string) => batches.value.find(b => b.id === id)
const batchLabel = (b: BlankBatch) => `${b.firstText}–${b.lastText} · ${t('سقف', 'ceiling')} ${money(b.ceiling)}`
const pad = (b: BlankBatch, n: number) => String(n).padStart(b.serialDigits, '0')
/** The lowest note of the batch neither used nor on another line of this form. */
function suggest(bookId: string, except?: Line): string {
  const b = batchOf(bookId)
  if (!b) return ''
  const taken = new Set([...b.sheets.map(s => s.serial), ...lines.value.filter(l => l !== except && l.bookId === bookId).map(l => Number(toLatinDigits(l.number)))])
  for (let n = b.firstSerial; n <= b.lastSerial; n++) if (!taken.has(n)) return pad(b, n)
  return ''
}
const aboveCeiling = (l: Line) => { const b = batchOf(l.bookId); return !!b && (parseAmount(l.amount) ?? 0) > b.ceiling }
function chooseBatch(l: Line, id: string) { l.bookId = id; l.number = id ? suggest(id, l) : '' }
const blank = (amount = ''): Line => {
  const bookId = usable.value[0]?.id ?? ''
  const l: Line = { key: nextKey++, bookId, number: '', dueDate: request.value?.dueDate ?? '', amount, checks: noChecks() }
  l.number = bookId ? suggest(bookId, l) : ''
  return l
}
const lines = ref<Line[]>([])
const total = computed(() => lines.value.reduce((s, l) => s + (parseAmount(l.amount) ?? 0), 0))
const left = computed(() => (request.value ? remainingOf(request.value) - total.value : 0))
/** «ثبت سفتهٔ بعدی»: a copy of the last note with the next number and what is still left of the request. */
function nextLine() {
  const last = lines.value[lines.value.length - 1]
  if (!last) return void lines.value.push(blank())
  const d = toLatinDigits(last.number)
  const next = last.bookId ? suggest(last.bookId) : /^\d+$/.test(d) ? String(BigInt(d) + 1n).padStart(d.length, '0') : ''
  lines.value.push({ ...last, key: nextKey++, number: next, amount: left.value > 0 ? String(left.value) : last.amount, checks: noChecks() })
}
function removeLine(i: number) { lines.value.splice(i, 1); if (!lines.value.length) lines.value.push(blank()) }
function tickAll(l: Line) { for (const [k] of checkNames) l.checks[k] = true }
const lineTitle = (l: Line, i: number) => t(`ردیف ${num(i + 1)}`, `Line ${i + 1}`) + (l.number.trim() ? ` – ${l.number.trim()}` : '')
/** A fresh sheet: one note, the next of the first usable batch (the old lines no longer hold any number). */
function resetLines(amount: string) { lines.value = []; lines.value = [blank(amount)] }
watch(request, r => { resetLines(r ? String(remainingOf(r)) : ''); preview.value = null })

function body(): { body: Record<string, unknown> } | { error: string } {
  if (!request.value) return { error: 'Payment.RequestRequired' }
  if (!normaliseJalali(date.value)) return { error: 'FiscalDate.Invalid' }
  for (const l of lines.value) {
    if (!l.number.trim() && !l.bookId) return { error: 'Instrument.NumberRequired' }
    if (aboveCeiling(l)) return { error: 'BlankNotes.AboveCeiling' }
    if (!onDemand.value && !normaliseJalali(l.dueDate)) return { error: l.dueDate.trim() ? 'FiscalDate.Invalid' : 'Instrument.DueDateRequired' }
    if (parseAmount(l.amount) === null) return { error: 'Money.NotPositive' }
  }
  if (lines.value.some(l => !checkNames.every(([k]) => l.checks[k] || notAsked(k)))) return { error: 'Payment.NoteChecksIncomplete' }
  const text = (s: string) => s.trim() || null
  return {
    body: {
      paymentRequestId: request.value.id, date: normaliseJalali(date.value), note: text(note.value), signerIds: signerIds.value,
      terms: {
        form: terms.form, maturity: terms.maturity, commitmentSubject: guarantee.value ? text(terms.commitmentSubject) : null,
        returnTerms: guarantee.value ? text(terms.returnTerms) : null, receivedBy: text(terms.receivedBy),
        receiverNationalCode: text(toLatinDigits(terms.receiverNationalCode)), receiverPhone: text(terms.receiverPhone), attachments: terms.attachments,
      },
      notes: lines.value.map(l => ({
        number: toLatinDigits(l.number.trim()) || null, blankNoteBookId: l.bookId || null, dueDate: onDemand.value ? null : normaliseJalali(l.dueDate), amount: parseAmount(l.amount),
        checks: { ...l.checks, paymentDate: !onDemand.value && l.checks.paymentDate },
      })),
    },
  }
}

const preview = ref<Voucher | null>(null)
const previewHint = ref('')
let timer: ReturnType<typeof setTimeout> | undefined
let run = 0
watch([lines, terms, date, signerIds, requestId], () => { clearTimeout(timer); timer = setTimeout(refreshPreview, 400) }, { deep: true })
async function refreshPreview() {
  const mine = ++run
  const req = body()
  if ('error' in req) { preview.value = null; previewHint.value = translate(req.error, props.locale); return }
  const r = await api.post<Voucher>('/api/cashflow/payments/notes/voucher-preview', req.body)
  if (mine !== run) return
  preview.value = r.ok ? r.value : null
  previewHint.value = r.ok ? '' : translate(r.code, props.locale)
}

const saving = ref(false)
const message = ref<{ kind: 'error' | 'ok'; text: string } | null>(null)
const saved = ref<PaymentSheet | null>(null)
const printing = ref(false)
async function save(thenPrint = false) {
  message.value = null
  const req = body()
  if ('error' in req) { message.value = { kind: 'error', text: translate(req.error, props.locale) }; return }
  saving.value = true
  try {
    const r = await api.post<string>('/api/cashflow/payments/notes', req.body)
    if (!r.ok) { message.value = { kind: 'error', text: translate(r.code, props.locale) }; return }
    const got = await api.get<PaymentSheet>(`/api/cashflow/payments/${r.value}`)
    saved.value = got.ok ? got.value : null
    printing.value = false
    message.value = { kind: 'ok', text: t(`برگ پرداخت سفتهٔ شمارهٔ ${got.ok ? num(got.value.number) : ''} ثبت شد و سفته‌ها تحویل‌شده ثبت شدند.`,
      `Note payment sheet no. ${got.ok ? got.value.number : ''} saved; the notes are recorded as handed over.`) }
    emit('saved', r.value)
    await loadBatches()
    requestId.value = ''
    note.value = ''
    Object.assign(terms, { commitmentSubject: '', returnTerms: '', receivedBy: '', receiverNationalCode: '', receiverPhone: '', attachments: noAttachments() })
    await A.load(year.value)
    if (thenPrint && saved.value) await print()
  } finally {
    saving.value = false
  }
}
async function loadBatches() {
  const r = await api.get<BlankBatch[]>('/api/cashflow/blank-notes')
  if (r.ok) batches.value = r.value
}
async function print() { printing.value = true; await nextTick(); window.print() }
function onKey(e: KeyboardEvent) { if (e.key === 'Enter' && e.ctrlKey) { e.preventDefault(); void save() } }
onMounted(async () => {
  const [, , c] = await Promise.all([L.load(), A.load(year.value), api.get<CompanyProfile>(COMPANY_PATH), loadBatches()])
  if (c.ok) company.value = c.value
  resetLines(request.value ? String(remainingOf(request.value)) : '')
})
</script>

<template>
  <form class="tr-form" @keydown="onKey" @submit.prevent="save()">
    <RequestPicker v-model="requestId" :requests="A.ofKind('Notes')" :locale="locale" :department-name="department"
                   :ref-titles="[refTitle(group?.reference1Id), refTitle(group?.reference2Id)]" />

    <fieldset>
      <legend>{{ t('مشخصات پرداخت', 'Payment') }}</legend>
      <label>{{ t('شماره برگ پرداخت سفته', 'Sheet no.') }} <span class="tr-box">{{ t('خودکار – پس از ثبت', 'Given when saved') }}</span></label>
      <label class="req">{{ t('تاریخ صدور و تحویل', 'Date issued and handed over') }} <input v-model="date" dir="ltr" placeholder="1405/09/08" /></label>
      <div class="tr-group wide">
        <span>{{ t('دلیل صدور سفته (از درخواست وجه)', 'Why the notes are issued (from the request)') }}</span>
        <div class="tr-ticks">
          <label><input type="radio" disabled :checked="!!request && !guarantee" /> {{ t('بابت بدهی (اسناد پرداختنی)', 'For a debt (notes payable)') }}</label>
          <label><input type="radio" disabled :checked="guarantee" /> {{ t('تضمین (انتظامی)', 'Guarantee (off balance)') }}</label>
        </div>
      </div>
    </fieldset>

    <fieldset class="tr-block">
      <legend>{{ t('مشخصات اشخاص', 'Persons') }}</legend>
      <div class="tr-scroll">
        <table class="tr-table">
          <thead><tr><th>{{ t('عنوان', 'Role') }}</th><th>{{ t('نام شخص / شرکت', 'Name') }}</th><th>{{ t('شماره حساب تفصیلی', 'Detail account') }}</th>
            <th>{{ t('کد ملی / شناسه ملی', 'National code / ID') }}</th><th>{{ t('شماره تماس', 'Phone') }}</th></tr></thead>
          <tbody>
            <tr><td>{{ t('صادرکننده و متعهد سفته', 'Issuer and obligor') }}</td><td>{{ company?.name || t('شرکت (مشخصات شرکت)', 'The company') }}</td>
              <td class="muted">—</td><td class="num">{{ company?.nationalId ?? '—' }}</td><td class="num">{{ company?.phone ?? '—' }}</td></tr>
            <tr><td>{{ t('ذینفع سفته', 'Beneficiary') }}</td><td>{{ request?.beneficiaryName ?? '—' }}</td><td class="num">{{ request?.beneficiaryDetailCode ?? '—' }}</td>
              <td class="muted">—</td><td class="muted">—</td></tr>
            <tr>
              <td>{{ t('تحویل‌گیرنده سفته', 'Received by') }}</td>
              <td><input v-model="terms.receivedBy" maxlength="500" :placeholder="t('نام تحویل‌گیرنده از طرف ذینفع', 'Name of the person taking the notes')" :aria-label="t('تحویل‌گیرنده', 'Received by')" /></td>
              <td class="muted">—</td>
              <td><input v-model="terms.receiverNationalCode" dir="ltr" inputmode="numeric" maxlength="11" :aria-label="t('کد ملی تحویل‌گیرنده', 'National code of the receiver')" /></td>
              <td><input v-model="terms.receiverPhone" dir="ltr" maxlength="30" :aria-label="t('شماره تماس تحویل‌گیرنده', 'Phone of the receiver')" /></td>
            </tr>
            <tr><td>{{ t('تحویل‌دهنده', 'Handed over by') }}</td><td>{{ t('خزانه‌داری (کاربر ثبت‌کننده)', 'Treasury (the user saving)') }}</td><td class="muted">—</td><td class="muted">—</td><td class="muted">—</td></tr>
          </tbody>
        </table>
      </div>
    </fieldset>

    <fieldset class="tr-block">
      <legend>{{ t('مشخصات سفته‌های صادره', 'Notes issued') }}</legend>
      <div class="tr-buttons" style="gap: .75rem 3rem; align-items: flex-start; margin-bottom: .6rem">
        <div class="tr-group">
          <span>{{ t('نوع سند', 'Document') }}</span>
          <div class="tr-ticks"><label v-for="k in Object.keys(formNames)" :key="k"><input v-model="terms.form" type="radio" name="tr-pay-note-form" :value="k" /> {{ pick(formNames, k) }}</label></div>
        </div>
        <div class="tr-group">
          <span>{{ t('نوع سررسید', 'Due') }}</span>
          <div class="tr-ticks">
            <label v-for="k in Object.keys(maturityNames)" :key="k"><input v-model="terms.maturity" type="radio" name="tr-pay-note-maturity" :value="k" /> {{ pick(maturityNames, k) }}</label>
            <span class="muted small">{{ t('با انتخاب «عندالمطالبه» ستون تاریخ سررسید غیرفعال می‌شود.', 'With «on demand» the due-date column is switched off.') }}</span>
          </div>
        </div>
      </div>
      <div class="tr-scroll">
        <table class="tr-table">
          <thead><tr><th>{{ t('ردیف', 'No.') }}</th><th>{{ t('دفتر سفته سفید', 'Blank note batch') }}</th><th>{{ t('شماره / شناسه سفته (شمارهٔ خزانه)', 'Note number (treasury serial)') }}</th><th>{{ t('تاریخ صدور', 'Issue date') }}</th>
            <th>{{ t('تاریخ سررسید', 'Due date') }}</th><th>{{ t('مبلغ تعهد (ریال)', 'Amount (Rial)') }}</th><th /></tr></thead>
          <tbody>
            <tr v-for="(l, i) in lines" :key="l.key">
              <td class="num">{{ num(i + 1) }}</td>
              <td>
                <select :value="l.bookId" :aria-label="t(`دفتر سفته ردیف ${num(i + 1)}`, `Batch of note ${i + 1}`)" @change="chooseBatch(l, ($event.target as HTMLSelectElement).value)">
                  <option value="">{{ t('بدون دفتر (سفتهٔ قدیمی)', 'No batch (older note)') }}</option>
                  <option v-for="b in batches.filter(x => (x.isActive && x.remaining > 0) || x.id === l.bookId)" :key="b.id" :value="b.id">{{ batchLabel(b) }}</option>
                </select>
              </td>
              <td class="req"><input v-model="l.number" dir="ltr" :aria-label="t(`شماره سفته ردیف ${num(i + 1)}`, `Number of note ${i + 1}`)" /></td>
              <td><input class="ro" disabled :value="normaliseJalali(date) ?? date" /></td>
              <td :class="{ req: !onDemand }">
                <input v-if="!onDemand" v-model="l.dueDate" dir="ltr" placeholder="1405/12/29" :aria-label="t(`تاریخ سررسید ردیف ${num(i + 1)}`, `Due date of note ${i + 1}`)" />
                <input v-else class="ro" disabled :value="t('عندالمطالبه', 'On demand')" />
              </td>
              <td class="req"><AmountInput v-model="l.amount" :decimals="0" :aria-label="t(`مبلغ تعهد ردیف ${num(i + 1)}`, `Amount of note ${i + 1}`)" />
                <small v-if="aboveCeiling(l)" class="tr-warn">{{ t(`بیش از سقف مبلغ این سفته (${money(batchOf(l.bookId)!.ceiling)})`, `Above the note's ceiling (${money(batchOf(l.bookId)!.ceiling)})`) }}</small></td>
              <td><button type="button" class="tr-link danger" @click="removeLine(i)">{{ t('حذف', 'Remove') }}</button></td>
            </tr>
          </tbody>
        </table>
      </div>
      <div class="tr-buttons" style="margin-top: .6rem"><button type="button" class="tr-secondary" @click="nextLine">{{ t('+ ثبت سفتهٔ بعدی', '+ Next note') }}</button></div>
      <div class="tr-totals">
        <span><span class="muted">{{ t('تعداد کل:', 'Count:') }}</span> <strong>{{ num(lines.length) }} {{ t('فقره', '') }}</strong></span>
        <span><span class="muted">{{ t('جمع مبلغ تعهد به عدد:', 'Total in figures:') }}</span> <strong class="num">{{ money(total) }} {{ t('ریال', 'Rial') }}</strong></span>
        <span v-if="request"><span class="muted">{{ t('باقیماندهٔ درخواست پس از این برگ:', 'Left on the request after this sheet:') }}</span> <strong class="num">{{ money(left) }}</strong></span>
        <span class="wide3"><span class="muted">{{ t('جمع مبلغ تعهد به حروف:', 'Total in words:') }}</span> <strong>{{ amountInWords(total) }} {{ t('ریال', 'Rial') }}</strong></span>
      </div>
    </fieldset>

    <fieldset>
      <legend>{{ t('اطلاعات تکمیلی', 'Supplementary information') }}</legend>
      <label class="wide">{{ t('موضوع تعهد (در سفتهٔ تضمینی)', 'What the guarantee secures') }}
        <VoiceInput v-model="terms.commitmentSubject" maxlength="500" :disabled="!guarantee" :locale="locale" :placeholder="t('مثلاً حسن انجام کار قرارداد ۴۵', 'e.g. performance of contract 45')" /></label>
      <label class="wide">{{ t('شرایط و مرجع تأیید استرداد سفته به شرکت', 'Terms of returning the note to the company') }}
        <VoiceInput v-model="terms.returnTerms" maxlength="500" :disabled="!guarantee" :locale="locale" :placeholder="t('مثلاً پس از تحویل قطعی کار', 'e.g. after final acceptance')" /></label>
      <div class="tr-group wide">
        <span>{{ t('پیوست‌ها', 'Attachments') }}</span>
        <div class="tr-ticks"><label v-for="[k, f, e] in attachmentNames" :key="k"><input v-model="terms.attachments[k]" type="checkbox" /> {{ t(f, e) }}</label></div>
      </div>
      <label>{{ t('شماره سند حسابداری', 'Voucher no.') }} <span class="tr-box">{{ t('پس از تایید سند', 'After the voucher is confirmed') }}</span></label>
    </fieldset>

    <fieldset class="tr-block">
      <legend>{{ t('کنترل و تأیید تحویل', 'Checks and hand-over') }}</legend>
      <p class="small" style="margin: 0 0 .4rem">{{ t('کنترل مشخصات روی هر سفته پیش از تحویل', 'Checked on each note before it is handed over') }}
        <span class="muted">{{ t('(موارد مادهٔ ۳۰۸ قانون تجارت؛ تا همهٔ موارد هر سفته تیک نخورد برگ ثبت نمی‌شود)', '(article 308 of the Commercial Code; the sheet is saved only when every item of each note is ticked)') }}</span></p>
      <div class="tr-scroll">
        <table class="tr-table">
          <thead><tr><th>{{ t('سفته', 'Note') }}</th><th v-for="[k, f, e] in checkNames" :key="k">{{ t(f, e) }}</th><th /></tr></thead>
          <tbody>
            <tr v-for="(l, i) in lines" :key="l.key">
              <td>{{ lineTitle(l, i) }}</td>
              <td v-for="[k, f, e] in checkNames" :key="k">
                <span v-if="notAsked(k)" class="muted small">{{ t('ندارد (عندالمطالبه)', 'none (on demand)') }}</span>
                <input v-else v-model="l.checks[k]" type="checkbox" :aria-label="`${t(f, e)} – ${lineTitle(l, i)}`" />
              </td>
              <td><button type="button" class="tr-link" @click="tickAll(l)">{{ t('همه کنترل شد', 'All checked') }}</button></td>
            </tr>
          </tbody>
        </table>
      </div>
      <p class="tr-msg warning">{{ t(noteHandOverText[0], noteHandOverText[1]) }}<template v-if="guarantee"> {{ t(guaranteeReturnText[0], guaranteeReturnText[1]) }}</template></p>
      <SignerPicker v-model="signerIds" :api="api" operation="NotePayment" :title="['پرداخت سفته', 'note payments']" :locale="locale" />
      <p class="muted small" style="margin: .4rem 0 0">{{ t('تحویل‌گیرنده، خزانه و امضاکنندگان مجاز برگ چاپی را امضا می‌کنند.', 'The receiver, the treasury and the authorised signatories sign the printed sheet.') }}</p>
      <label style="margin-top: .6rem">{{ t('توضیحات', 'Remarks') }} <VoiceInput v-model="note" multiline rows="2" maxlength="500" :locale="locale" /></label>
    </fieldset>

    <div class="tr-buttons">
      <strong>{{ t('جمع (ریال):', 'Total (Rial):') }} <span class="num">{{ money(total) }}</span></strong>
      <button type="submit" :disabled="saving">{{ t('ثبت برگ پرداخت (Ctrl+Enter)', 'Save sheet (Ctrl+Enter)') }}</button>
      <button type="button" class="tr-secondary" :disabled="saving" @click="save(true)">{{ t('ثبت و چاپ برگ پرداخت', 'Save and print') }}</button>
      <button v-if="saved" type="button" class="tr-secondary" @click="print">{{ t(`چاپ برگ پرداخت شمارهٔ ${num(saved.number)}`, `Print sheet no. ${saved.number}`) }}</button>
    </div>
    <p v-if="message" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>
    <VoucherTable v-if="preview" :voucher="preview" :locale="locale" :account-name="L.accountName" />
    <p v-else class="muted small">{{ t('سند حسابداری این پرداخت پس از تکمیل فرم اینجا نمایش داده می‌شود.', 'The voucher of this payment is shown here once the form is filled in.') }}
      <template v-if="previewHint"> ({{ previewHint }})</template></p>
    <PaymentPrint v-if="saved && printing" :api="api" :api-base="apiBase" :sheet="saved" :locale="locale" :department-name="department(saved.departmentId)" />
  </form>
</template>

<style scoped src="@treasury/cashflow-ui/forms.css"></style>
<style scoped>
.tr-warn { display: block; color: #b42318; font-weight: 600; font-size: .8rem; }
.tr-table select { min-width: 11rem; max-width: 16rem; padding: .4rem; border: 1px solid #cbd2d9; border-radius: 6px; font: inherit; background: #fff; }
</style>
