<script setup lang="ts">
/**
 * «پرداخت از طریق چک» (new-version manual «پرداخت چک (صدور چک)»): an approved request to be paid by cheque is chosen and its details are
 * carried to the form. One request may be paid with several cheques from several bank accounts («ثبت چک بعدی»), some current and some
 * post-dated; the first cheque takes the remaining amount, each next one what is still left. Each cheque takes the next unused sheet of
 * the chosen cheque book unless a sheet number is typed. The date is today's and may be moved back no earlier than the last cheque sheet
 * and the request. The voucher is shown under the form while it is filled. After saving, each cheque is ticked «ثبت صیادی شد» and then
 * handed to its beneficiary; the sheet can be printed for the signatures.
 * Owner's report no. 3 on the cloud treasury (30 Nov 2026):
 * - item 13: when the amount of a cheque is changed, what is left of the request moves to the next cheque by itself (a new cheque is
 *   added when there is none), and so on down the cheques (`rebalance`); the cheques of a sheet make exactly what remains of the request
 *   (answer to QK2);
 * - item 3: cheques are issued only once the beneficiary's bank name, account number and Sheba are in Basic Information; the form says
 *   so and F4 opens the beneficiary's form at its bank details.
 * Cheque printing (owner's answers to Q14 and Q15, 1 Dec 2026): under each cheque the issuer ticks the fixed texts to print on it, from
 * the list «عبارت‌های چاپ روی چک» of Basic Information, and chooses Rial (default) or Toman for its amount.
 */
import VoiceInput from '@treasury/ui-kit/VoiceInput.vue'
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { amountInWords, createApi, formatAmount, normaliseJalali, parseAmount, todayJalali, toLatinDigits, translate, type Locale } from '@treasury/ui-kit'
import AmountInput from '@treasury/ui-kit/AmountInput.vue'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'
import { useLookups } from '@treasury/cashflow-ui/lookups'
import VoucherTable, { type Voucher } from '@treasury/cashflow-ui/VoucherTable.vue'
import RequestPicker from './RequestPicker.vue'
import SignerPicker from './SignerPicker.vue'
import IssuedInstruments from './IssuedInstruments.vue'
import PaymentPrint from './PaymentPrint.vue'
import BalanceBar from './BalanceBar.vue'
import PaymentExtras, { type AdjustmentRow, type CollectiveRow } from './PaymentExtras.vue'
import { chequeKindNames, rebalance, remainingOf, useApproved, type PaymentSheet, extrasBody } from './payments'
import QuickAdd from '@treasury/ui-kit/QuickAdd.vue'
import PartyForm from '@treasury/ui-kit/PartyForm.vue'

interface Book { id: string; bankAccountId: string; serial: string; nextSheet: number | null; remainingSheets: number; isActive: boolean; serialDigits: number }
interface Line {
  key: number; accountId: string; bookId: string; kind: string; dueDate: string; amount: string; sheet: string; rate: string
  /** Printed on the cheque (Q14, Q15). */
  texts: string[]; unit: 'Rial' | 'Toman'
}

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; fiscalYear?: number; requestId?: string }>(),
  { apiBase: '', locale: 'fa', token: undefined, fiscalYear: undefined, requestId: '' })
const emit = defineEmits<{ saved: [id: string] }>()
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const money = (n: number) => formatAmount(n, props.locale)
const num = (n: number) => (fa.value ? n.toLocaleString('fa-IR', { useGrouping: false }) : String(n))
const L = useLookups(api)
const A = useApproved(api)
const year = computed(() => props.fiscalYear ?? Number(todayJalali().slice(0, 4)))

const requestId = ref(props.requestId)
const request = computed(() => A.approved.value.find(r => r.id === requestId.value) ?? null)
const date = ref(todayJalali())
const note = ref('')
const signerIds = ref<string[]>([])
const books = ref<Book[]>([])
/** «عبارت‌های چاپ روی چک» of Basic Information, the active ones (owner's answer to Q14). */
const chequeTexts = ref<string[]>([])
function toggleText(l: Line, text: string, on: boolean) {
  l.texts = on ? [...l.texts.filter(x => x !== text), text] : l.texts.filter(x => x !== text)
}
const refTitle = (id: string | null | undefined) => L.references.value.find(r => r.id === id)?.name ?? ''
const group = computed(() => L.groups.value.find(g => g.id === request.value?.purposeGroupId))
const department = (id: string | null) => L.departments.value.find(d => d.id === id)?.name ?? ''
const accountTitle = (id: string | null) => { const a = L.bankAccounts.value.find(x => x.id === id); return a ? L.accountTitle(a) : '' }

/** Accounts with an active cheque book, in the request's currency. */
const accountChoices = computed<Choice[]>(() => L.bankAccounts.value
  .filter(a => a.isActive && books.value.some(b => b.bankAccountId === a.id && b.isActive) && (!request.value || a.currencyCode === request.value.currency))
  .map(a => ({ value: a.id, label: L.accountTitle(a) })))
const bookChoices = (l: Line): Choice[] => books.value.filter(b => b.bankAccountId === l.accountId && b.isActive)
  .map(b => ({ value: b.id, label: t(`سری ${b.serial} – برگ بعدی ${b.nextSheet ?? '—'}`, `Series ${b.serial} – next ${b.nextSheet ?? '—'}`) }))
const kindChoices = computed<Choice[]>(() => {
  const guarantee = request.value?.method === 'GuaranteeCheque'
  return Object.entries(chequeKindNames).filter(([k]) => (k === 'Guarantee') === guarantee).map(([value, [f, e]]) => ({ value, label: fa.value ? f : e }))
})
const foreign = computed(() => !!request.value && request.value.currency !== 'IRR')

let nextKey = 1
const defaultKind = () => (request.value?.method === 'GuaranteeCheque' ? 'Guarantee' : request.value?.method === 'PostDatedCheque' ? 'PostDated' : 'Current')
const lines = ref<Line[]>([])
const total = computed(() => lines.value.reduce((s, l) => s + (parseAmount(l.amount) ?? 0), 0))
/** Every account on the form with what its current cheques take from it now (a post-dated cheque leaves on its due date). */
const byAccount = computed(() => [...new Set(lines.value.map(l => l.accountId).filter(Boolean))].map(id => ({
  id, amount: lines.value.filter(l => l.accountId === id && l.kind === 'Current').reduce((s, l) => s + (parseAmount(l.amount) ?? 0), 0),
})))
const savedCount = ref(0)
const left = computed(() => (request.value ? remainingOf(request.value) - total.value : 0))
function blank(amount: number): Line {
  const from = request.value?.payFromKind === 'BankAccount' ? request.value.payFromId ?? '' : ''
  const accountId = accountChoices.value.some(c => c.value === from) ? from : (accountChoices.value[0]?.value ?? '')
  const bookId = books.value.find(b => b.bankAccountId === accountId && b.isActive)?.id ?? ''
  return { key: nextKey++, accountId, bookId, kind: defaultKind(), dueDate: defaultKind() === 'PostDated' ? request.value?.dueDate ?? '' : '', amount: amount > 0 ? String(amount) : '', sheet: '', rate: '',
    texts: [], unit: 'Rial' }
}
/** «ثبت چک بعدی»: the next cheque takes what is still left of the request, from the same account. */
function nextLine() {
  const last = lines.value[lines.value.length - 1]
  const l = blank(left.value)
  if (last) Object.assign(l, { accountId: last.accountId, bookId: last.bookId, kind: last.kind, rate: last.rate, texts: [...last.texts], unit: last.unit })
  lines.value.push(l)
}
/** Report no. 3, item 13: once a cheque's amount is left, the next cheque takes what is left of the request. */
function settle(i: number) {
  if (!request.value) return
  const r = rebalance(lines.value.map(l => parseAmount(l.amount) ?? 0), i, remainingOf(request.value))
  r.amounts.forEach((a, j) => { if (j > i && (parseAmount(lines.value[j]!.amount) ?? 0) !== a) lines.value[j]!.amount = a > 0 ? String(a) : '' })
  if (r.add > 0) nextLine()
}
function onAccount(l: Line, id: string) {
  l.accountId = id
  l.bookId = books.value.find(b => b.bankAccountId === id && b.isActive)?.id ?? ''
}
watch(request, r => { lines.value = r ? [blank(remainingOf(r))] : []; collective.value = []; hasCollective.value = !!request.value?.hasMainBeneficiaries; adjustments.value = []; preview.value = null })

// ---- request, preview, save ----
function body(): { body: Record<string, unknown> } | { error: string } {
  if (!request.value) return { error: 'Payment.RequestRequired' }
  if (hasCollective.value && !collective.value.length) return { error: 'Payment.CollectiveRequired' }
  if (!normaliseJalali(date.value)) return { error: 'FiscalDate.Invalid' }
  if (!lines.value.length) return { error: 'Payment.NoCheques' }
  // Owner's answer to QK2: the cheques make exactly what remains of the request.
  if (Math.abs(left.value) > 0.004) return { error: 'Payment.ChequesNotEqualRequest' }
  for (const l of lines.value) {
    if (!l.accountId) return { error: 'Payment.BankAccountNotFound' }
    if (!l.bookId) return { error: 'Payment.ChequeBookNotFound' }
    if (parseAmount(l.amount) === null) return { error: 'Money.NotPositive' }
    if (l.kind === 'PostDated' && !normaliseJalali(l.dueDate)) return { error: 'Payment.PostDatedDueDate' }
    if (l.kind === 'Current' && l.dueDate.trim() && !normaliseJalali(l.dueDate)) return { error: 'FiscalDate.Invalid' }
    if (foreign.value && !(parseAmount(l.rate) ?? 0)) return { error: 'Money.RateRequired' }
  }
  return {
    body: {
      ...extrasBody(collective.value, adjustments.value, parseAmount),
      paymentRequestId: request.value.id, date: normaliseJalali(date.value), note: note.value.trim() || null, signerIds: signerIds.value,
      cheques: lines.value.map(l => ({
        bankAccountId: l.accountId, chequeBookId: l.bookId, kind: l.kind, amount: parseAmount(l.amount), dueDate: l.kind === 'PostDated' || (l.kind === 'Current' && l.dueDate.trim()) ? normaliseJalali(l.dueDate) : null,
        sheetNumber: l.sheet.trim() ? Number(toLatinDigits(l.sheet.trim())) : null, rateToRial: foreign.value ? parseAmount(l.rate) : null,
        texts: l.texts, unit: l.unit,
      })),
    },
  }
}

/** Declared before the watchers that read them. */
const collective = ref<CollectiveRow[]>([])
/** «پرداخت جمعی دارد» of this sheet: starts as the request says, changeable here (owner's report no. 2 on the cloud treasury, item 10). */
const hasCollective = ref(false)
const adjustments = ref<AdjustmentRow[]>([])
const preview = ref<Voucher | null>(null)
const previewHint = ref('')
let timer: ReturnType<typeof setTimeout> | undefined
let run = 0
watch([lines, date, signerIds, collective, adjustments], () => { clearTimeout(timer); timer = setTimeout(refreshPreview, 400) }, { deep: true })
async function refreshPreview() {
  const mine = ++run
  const req = body()
  if ('error' in req) { preview.value = null; previewHint.value = translate(req.error, props.locale); return }
  const r = await api.post<Voucher>('/api/cashflow/payments/cheques/voucher-preview', req.body)
  if (mine !== run) return
  preview.value = r.ok ? r.value : null
  previewHint.value = r.ok ? '' : translate(r.code, props.locale)
}

const saving = ref(false)
const message = ref<{ kind: 'error' | 'ok'; text: string } | null>(null)
const saved = ref<PaymentSheet | null>(null)
const printing = ref(false)
async function reloadSaved() {
  if (!saved.value) return
  const r = await api.get<PaymentSheet>(`/api/cashflow/payments/${saved.value.id}`)
  if (r.ok) saved.value = r.value
}
async function save(thenPrint = false) {
  message.value = null
  const req = body()
  if ('error' in req) { message.value = { kind: 'error', text: translate(req.error, props.locale) }; return }
  saving.value = true
  try {
    const r = await api.post<string>('/api/cashflow/payments/cheques', req.body)
    if (!r.ok) { message.value = { kind: 'error', text: translate(r.code, props.locale) }; return }
    const got = await api.get<PaymentSheet>(`/api/cashflow/payments/${r.value}`)
    saved.value = got.ok ? got.value : null
    printing.value = false
    message.value = { kind: 'ok', text: t(`برگ پرداخت چک شمارهٔ ${got.ok ? num(got.value.number) : ''} ثبت شد. پس از ثبت هر چک در سامانهٔ صیاد، «ثبت صیادی شد» را تیک بزنید و سپس چک را تحویل دهید.`,
      `Cheque payment sheet no. ${got.ok ? got.value.number : ''} saved. Tick «recorded in Sayad» for each cheque once it is recorded there, then hand it over.`) }
    emit('saved', r.value)
    savedCount.value++
    requestId.value = ''
    note.value = ''
    await Promise.all([A.load(year.value), loadBooks()])
    if (thenPrint && saved.value) await print()
  } finally {
    saving.value = false
  }
}
async function print() { printing.value = true; await nextTick(); window.print() }
async function loadBooks() {
  const r = await api.get<Book[]>('/api/cashflow/cheque-books')
  if (r.ok) books.value = r.value
}
/** Report no. 3, item 3: the beneficiary's form at its bank details (F4), when the cheques wait for them. */
const bankMissing = computed(() => previewHint.value === translate('Payment.BeneficiaryBankMissing', props.locale) || message.value?.text === translate('Payment.BeneficiaryBankMissing', props.locale))
const beneficiaryEntry = ref<Record<string, unknown> | null>(null)
async function openBankDetails() {
  if (!request.value) return
  const r = await api.get<Record<string, unknown>[]>('/api/reference/beneficiaries?includeInactive=true&role=Beneficiary')
  beneficiaryEntry.value = r.ok ? r.value.find(b => b.detailCode === request.value!.beneficiaryDetailCode) ?? null : null
}
function bankSaved() {
  beneficiaryEntry.value = null
  message.value = { kind: 'ok', text: t('اطلاعات بانکی ذینفع در اطلاعات پایه تکمیل شد.', "The beneficiary's bank details are completed in Basic Information.") }
  void refreshPreview()
}
function onKey(e: KeyboardEvent) {
  if (e.key === 'F4') { e.preventDefault(); void openBankDetails(); return }
  if (e.key === 'Enter' && e.ctrlKey) { e.preventDefault(); void save() }
}
async function loadTexts() {
  const r = await api.get<{ name: string; isActive: boolean }[]>('/api/reference/cheque-texts')
  if (r.ok) chequeTexts.value = r.value.filter(x => x.isActive !== false).map(x => x.name)
}
onMounted(async () => { await Promise.all([L.load(), A.load(year.value), loadBooks(), loadTexts()]); if (request.value) lines.value = [blank(remainingOf(request.value))] })
</script>

<template>
  <form class="tr-form" @keydown="onKey" @submit.prevent="save()">
    <RequestPicker v-model="requestId" :requests="A.ofKind('Cheques')" :locale="locale" :department-name="department"
                   :ref-titles="[refTitle(group?.reference1Id), refTitle(group?.reference2Id)]" />

    <fieldset>
      <legend>{{ t('مشخصات برگ پرداخت', 'Payment sheet') }}</legend>
      <label>{{ t('شماره سریال برگ پرداخت', 'Sheet no.') }} <span class="tr-box">{{ t('خودکار – پس از ثبت', 'Given when saved') }}</span></label>
      <label class="req">{{ t('تاریخ صدور / پرداخت', 'Date') }} <input v-model="date" dir="ltr" placeholder="1405/09/08" /></label>
      <label>{{ t('ساعت', 'Time') }} <span class="tr-box">{{ t('ساعت کامپیوتر هنگام ثبت', "The computer's time when saved") }}</span></label>
    </fieldset>

    <fieldset class="tr-block">
      <legend>{{ t('چک‌های صادره', 'Cheques') }}</legend>
      <p v-if="!request" class="muted small">{{ t('ابتدا درخواست وجه را انتخاب کنید.', 'Choose the payment request first.') }}</p>
      <div v-else class="tr-scroll">
        <table class="tr-table">
          <thead>
            <tr><th>{{ t('ردیف', 'No.') }}</th><th>{{ t('نوع چک', 'Kind') }}</th><th>{{ t('شماره حساب جاری', 'Current account') }}</th><th>{{ t('دسته چک', 'Cheque book') }}</th>
              <th>{{ t('شماره چک', 'Cheque no.') }}</th><th>{{ t('سررسید', 'Due') }}</th><th>{{ t('مبلغ', 'Amount') }}</th><th v-if="foreign">{{ t('نرخ ارز', 'Rate') }}</th><th /></tr>
          </thead>
          <tbody>
            <template v-for="(l, i) in lines" :key="l.key">
            <tr>
              <td class="num">{{ num(i + 1) }}</td>
              <td style="min-width: 9rem"><SearchSelect v-model="l.kind" :options="kindChoices" :aria-label="t(`نوع چک ردیف ${num(i + 1)}`, `Kind of cheque ${i + 1}`)" /></td>
              <td style="min-width: 14rem" class="req">
                <SearchSelect :model-value="l.accountId" :options="accountChoices" required :aria-label="t(`حساب بانکی ردیف ${num(i + 1)}`, `Bank account of cheque ${i + 1}`)"
                              :none-text="t('حساب جاری با دسته چک فعال تعریف نشده است', 'No account with an active cheque book')" @update:model-value="onAccount(l, $event)" />
              </td>
              <td style="min-width: 11rem"><SearchSelect v-model="l.bookId" :options="bookChoices(l)" required :aria-label="t(`دسته چک ردیف ${num(i + 1)}`, `Cheque book of cheque ${i + 1}`)" /></td>
              <td><input v-model="l.sheet" dir="ltr" inputmode="numeric" :placeholder="t('خودکار', 'Next')" :aria-label="t(`شماره چک ردیف ${num(i + 1)}`, `Number of cheque ${i + 1}`)" /></td>
              <td :class="{ req: l.kind === 'PostDated' }">
                <input v-if="l.kind === 'PostDated'" v-model="l.dueDate" dir="ltr" placeholder="1405/12/01" :aria-label="t(`سررسید ردیف ${num(i + 1)}`, `Due date of cheque ${i + 1}`)" />
                <!-- Owner, 1 Dec 2026: a current cheque is due no later than the computer's date plus one day; empty: the sheet's date. -->
                <template v-else-if="l.kind === 'Current'">
                  <input v-model="l.dueDate" dir="ltr" :placeholder="normaliseJalali(date) ?? date" :aria-label="t(`تاریخ چک روز ردیف ${num(i + 1)}`, `Date of current cheque ${i + 1}`)" />
                  <small class="muted">{{ t('امروز یا فردا', 'today or tomorrow') }}</small>
                </template>
                <input v-else class="ro" disabled :value="t('ندارد', 'none')" />
              </td>
              <td class="req" @focusout="settle(i)"><AmountInput v-model="l.amount" :decimals="foreign ? 2 : 0" :aria-label="t(`مبلغ ردیف ${num(i + 1)}`, `Amount of cheque ${i + 1}`)" /></td>
              <td v-if="foreign" class="req"><AmountInput v-model="l.rate" :decimals="0" :aria-label="t(`نرخ ارز ردیف ${num(i + 1)}`, `Rate of cheque ${i + 1}`)" /></td>
              <td><button type="button" class="tr-link danger" @click="lines.splice(i, 1)">{{ t('حذف', 'Remove') }}</button></td>
            </tr>
            <!-- Owner's answers to Q14 and Q15: what is printed on this cheque besides its values. -->
            <tr class="tr-print-row">
              <td />
              <td :colspan="foreign ? 8 : 7"><div class="tr-print-choices">
                <label class="tr-unit">{{ t('مبلغ به', 'Amount in') }}
                  <select v-model="l.unit" :aria-label="t(`واحد مبلغ چک ردیف ${num(i + 1)}`, `Unit of cheque ${i + 1}`)">
                    <option value="Rial">{{ t('ریال', 'Rial') }}</option><option value="Toman">{{ t('تومان', 'Toman') }}</option>
                  </select>
                </label>
                <span class="muted small">{{ t('چاپ روی چک:', 'Printed on the cheque:') }}</span>
                <label v-for="x in chequeTexts" :key="x" class="tr-check tr-chip">
                  <input type="checkbox" :checked="l.texts.includes(x)" @change="toggleText(l, x, ($event.target as HTMLInputElement).checked)" /> {{ x }}
                </label>
                <span v-if="!chequeTexts.length" class="muted small">{{ t('عبارتی در اطلاعات پایه ← «عبارت‌های چاپ روی چک» نیست.', 'No text in Basic Information → texts printed on cheques.') }}</span>
              </div></td>
            </tr>
            </template>
          </tbody>
        </table>
      </div>
      <div v-if="request" class="tr-buttons" style="margin-top: .6rem">
        <button type="button" class="tr-secondary" @click="nextLine">{{ t('+ ثبت چک بعدی', '+ Next cheque') }}</button>
        <span class="muted small">{{ t('یک درخواست وجه ممکن است با چند چک و از چند حساب بانکی پرداخت شود.', 'One request may be paid with several cheques from several accounts.') }}</span>
      </div>
      <div v-if="request" class="bars">
        <BalanceBar v-for="a in byAccount" :key="a.id" :api="api" kind="BankAccount" :account-id="a.id" :title="accountTitle(a.id)" :amount="a.amount"
                    :currency="request.currency" :locale="locale" :refresh-key="savedCount" />
      </div>
      <div v-if="request" class="tr-totals">
        <span><span class="muted">{{ t('جمع چک‌ها:', 'Total:') }}</span> <strong class="num">{{ money(total) }} {{ request.currency }}</strong></span>
        <span><span class="muted">{{ t('باقیماندهٔ درخواست پس از این برگ:', 'Left on the request after this sheet:') }}</span>
          <strong :class="['num', { 'tr-missing': left < 0 }]">{{ money(left) }}</strong></span>
        <span v-if="left > 0" class="wide3 tr-left-note">{{ t(`جمع چک‌ها ${money(left)} کمتر از مانده درخواست است؛ جمع چک‌ها باید برابر مانده درخواست باشد.`,
          `The cheques are ${money(left)} short of the request; together they must make what remains of it.`) }}</span>
        <span class="wide3"><span class="muted">{{ t('جمع به حروف:', 'In words:') }}</span> <strong>{{ amountInWords(total) }} {{ request.currency === 'IRR' ? t('ریال', 'Rial') : request.currency }}</strong></span>
      </div>
    </fieldset>

    <PaymentExtras v-if="request" v-model:collective="collective" v-model:adjustments="adjustments" :locale="locale" v-model:has-collective="hasCollective" :beneficiaries="L.beneficiaries.value" :api-base="apiBase" :token="token" @added="L.load()"
                   :total="total" :groups="L.groups.value" :ledger="L.ledger.value" />
    <fieldset class="tr-block">
      <legend>{{ t('امضا و توضیحات', 'Signatures and remarks') }}</legend>
      <SignerPicker v-model="signerIds" :api="api" operation="ChequePayment" :title="['پرداخت چک', 'cheque payments']" :locale="locale" />
      <label style="margin-top: .6rem">{{ t('توضیحات', 'Remarks') }} <VoiceInput v-model="note" multiline rows="2" maxlength="500" :locale="locale" /></label>
      <p class="muted small" style="margin: .4rem 0 0">{{ t('چاپ مشخصات روی برگهٔ چک (حذف حواله‌کرد، در وجه حامل، غیر قابل انتقال …) با چاپ چک ساخته می‌شود.',
        'Printing on the cheque itself (bearer, not transferable …) comes with cheque printing.') }}</p>
    </fieldset>

    <p v-if="bankMissing" class="tr-msg error" role="alert">{{ translate('Payment.BeneficiaryBankMissing', locale) }}
      <button type="button" class="tr-link" @click="openBankDetails">{{ t('تکمیل اطلاعات بانکی ذینفع (F4)', "Complete the beneficiary's bank details (F4)") }}</button></p>
    <QuickAdd v-if="beneficiaryEntry" :title="t('تکمیل اطلاعات بانکی ذینفع (F4)', 'Complete the beneficiary’s bank details (F4)')"
              :note="t('همان فرم اطلاعات پایه ← «ذینفعان»؛ آنچه اینجا ثبت شود در اطلاعات پایه هم ثبت می‌شود.', 'The form of Basic Information → Beneficiaries; what is saved here is saved there too.')"
              @close="beneficiaryEntry = null">
      <PartyForm :api-base="apiBase" :locale="locale" :token="token" :editing="beneficiaryEntry as any" focus="bank" @saved="bankSaved" @cancel="beneficiaryEntry = null" />
    </QuickAdd>
    <div class="tr-buttons">
      <button type="submit" :disabled="saving">{{ t('ثبت برگ پرداخت (Ctrl+Enter)', 'Save sheet (Ctrl+Enter)') }}</button>
      <button type="button" class="tr-secondary" :disabled="saving" @click="save(true)">{{ t('ثبت و چاپ برگ پرداخت', 'Save and print') }}</button>
      <button v-if="saved" type="button" class="tr-secondary" @click="print">{{ t(`چاپ برگ پرداخت شمارهٔ ${num(saved.number)}`, `Print sheet no. ${saved.number}`) }}</button>
    </div>
    <p v-if="message" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>
    <fieldset v-if="saved" class="tr-block">
      <legend>{{ t(`چک‌های برگ پرداخت شمارهٔ ${num(saved.number)}`, `Cheques of sheet no. ${saved.number}`) }}</legend>
      <IssuedInstruments :lines="saved.instruments ?? []" :api-base="apiBase" :locale="locale" :token="token" :account-title="accountTitle" @changed="reloadSaved" />
    </fieldset>
    <VoucherTable v-if="preview" :voucher="preview" :locale="locale" :account-name="L.accountName" />
    <p v-else class="muted small">{{ t('سند حسابداری این پرداخت پس از تکمیل فرم اینجا نمایش داده می‌شود.', 'The voucher of this payment is shown here once the form is filled in.') }}
      <template v-if="previewHint"> ({{ previewHint }})</template></p>
    <PaymentPrint v-if="saved && printing" :api="api" :api-base="apiBase" :sheet="saved" :locale="locale" :account-title="accountTitle"
                  :department-name="department(saved.departmentId)" />
  </form>
</template>

<style scoped src="@treasury/cashflow-ui/forms.css"></style>
<style scoped>
.tr-missing { color: #b42318; }
.tr-left-note { color: #7a5200; font-size: .85rem; }
.tr-print-row td { border-top: 0; padding-top: 0; background: #fafcff; }
.tr-chip { display: inline-flex; margin-inline: .5rem; font-size: .82rem; white-space: nowrap; }
.tr-unit { display: inline-flex; flex-direction: row; align-items: center; gap: .3rem; margin-inline-end: .75rem; font-size: .82rem; }
/* Stays in view while the table scrolls sideways, and wraps on a phone. */
.tr-print-choices { position: sticky; right: 0; display: flex; flex-wrap: wrap; align-items: center; gap: .3rem 0; max-width: calc(100vw - 8rem); }
.bars { display: grid; gap: .4rem; margin-top: .6rem; }
</style>
