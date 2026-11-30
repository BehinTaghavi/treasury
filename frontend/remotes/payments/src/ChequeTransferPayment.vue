<script setup lang="ts">
/**
 * «پرداخت – ثبت انتقال (خرج چک)» (owner, 29 Nov 2026: the payment forms in a micro-frontend of their own; «خرج چک» is one of the ways
 * of paying). The rule is the owner's of 19 Nov 2026 («ثبت انتقال (خرج چک)», docs/decisions.md): a received cheque pays an approved
 * payment request of the kind «ثبت انتقال (خرج چک)» written for that very cheque; the cheque must first be «ثبت صیادی شد»; with the
 * date and the tracking code of the transfer in Sayad its status becomes «ثبت انتقال شد (خرج چک شد)», and the payment sheet («برگ پرداخت
 * – رسید واگذاری چک») is printed for the signatures.
 * This screen starts from the payment side: the approved requests waiting for their cheque, each with its cheque's latest status. The
 * transfer itself is the same command as on «دریافت‌ها → عملیات چک‌های دریافتی» (cashflow-svc `POST instruments/{id}/endorse`), so the
 * cheque's history, its voucher (Dr the purpose group / Cr «اسناد نزد صندوق», confirmed on the cheque card) and the payment of the
 * request (requests-svc) are the same whichever screen records it. Recorded transfers are listed under the form for printing the sheet.
 */
import { computed, nextTick, onMounted, reactive, ref, watch } from 'vue'
import { chequeStateName, createApi, formatAmount, normaliseJalali, todayJalali, translate, type Locale } from '@treasury/ui-kit'
import ChequeTransferPrint from '@treasury/cashflow-ui/ChequeTransferPrint.vue'
import { companyLogoReader, loadTransferSheet, printSheetWhenReady, type TransferSheet } from '@treasury/cashflow-ui/transferSheet'
import DateInput from '@treasury/ui-kit/DateInput.vue'
import VoiceInput from '@treasury/ui-kit/VoiceInput.vue'

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; fiscalYear?: number }>(),
  { apiBase: '', locale: 'fa', token: undefined, fiscalYear: undefined })
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)
const fa = computed(() => props.locale === 'fa')
const money = (n: number) => formatAmount(n, props.locale)
const num = (n: number | string) => (fa.value ? String(n).replace(/\d/g, d => '۰۱۲۳۴۵۶۷۸۹'[Number(d)]!) : String(n))

/** An approved or paid request of the kind «ثبت انتقال (خرج چک)» (requests-svc `PaymentRequestView`). */
interface TransferRequest {
  id: string; fiscalYear: number; number: number; date: string; beneficiaryName: string; beneficiaryDetailCode: string; purposeGroupName: string; purpose: string
  amount: number; currency: string; paidAmount: number; method: string; state: string
  cheque: { instrumentId: string; number: string; dueDate: string | null; payerName: string; bankName: string | null; sayadId: string | null } | null
}
/** The cheque as cashflow-svc has it now. */
interface ChequeNow { id: string; kind: string; state: string; allowedActions: string[]; amount: number; currency: string; dueDate: string | null; number: string | null }

const year = computed(() => props.fiscalYear ?? Number(todayJalali().slice(0, 4)))
const requests = ref<TransferRequest[]>([])
const cheques = reactive<Record<string, ChequeNow | null>>({})
const loaded = ref(false)
const message = ref<{ kind: 'ok' | 'error' | 'warning'; text: string } | null>(null)
const show = (kind: 'ok' | 'error' | 'warning', text: string) => { message.value = { kind, text } }

/** The requests of this fiscal year and the one before (a cheque promised late in a year may be handed on early in the next). */
async function load() {
  const lists = await Promise.all([year.value - 1, year.value].flatMap(y => ['Approved', 'Paid'].map(state =>
    api.get<TransferRequest[]>(`/api/requests/payment-requests?year=${y}&state=${state}`))))
  const failed = lists.find(r => !r.ok)
  if (failed && !failed.ok) show('error', translate(failed.code, props.locale))
  requests.value = lists.flatMap(r => (r.ok ? r.value : [])).filter(r => r.method === 'ChequeTransfer' && r.cheque)
  await Promise.all(requests.value.map(async r => {
    const c = await api.get<ChequeNow>(`/api/cashflow/instruments/${r.cheque!.instrumentId}`)
    cheques[r.cheque!.instrumentId] = c.ok ? c.value : null
  }))
  loaded.value = true
}

const chequeOf = (r: TransferRequest) => (r.cheque ? cheques[r.cheque.instrumentId] ?? null : null)
/** Waiting: approved and its cheque not handed on yet. Done: the cheque is «ثبت انتقال شد», whatever the request's state. */
const waiting = computed(() => requests.value.filter(r => r.state === 'Approved' && chequeOf(r)?.state !== 'Endorsed'))
const done = computed(() => requests.value.filter(r => chequeOf(r)?.state === 'Endorsed'))
const canTransfer = (r: TransferRequest) => !!chequeOf(r)?.allowedActions.includes('Endorse')
const stateName = (c: ChequeNow | null) => (c ? chequeStateName(c.state, props.locale, c.kind) : t('خوانده نشد', 'not read'))
/** Why a waiting request cannot be paid yet, in words the user can act on. */
function waitsFor(r: TransferRequest): string {
  const c = chequeOf(r)
  if (!c) return t('چک این درخواست در خزانه‌داری خوانده نشد.', 'The cheque of this request could not be read.')
  if (c.state === 'InCashDesk') return t('چک هنوز «ثبت صیادی» نشده است: ابتدا در «دریافت‌ها ← عملیات چک‌های دریافتی» ثبت صیادی آن را ثبت کنید.',
    'The cheque is not registered in Sayad yet: record «ثبت صیادی» under Receipts → Received cheque operations first.')
  return t(`چک در وضعیت «${stateName(c)}» است و دیگر برای این پرداخت منتقل نمی‌شود.`, `The cheque is "${stateName(c)}" and can no longer be handed on for this payment.`)
}

// ---- the transfer of one cheque ----
interface Holder { id: string; fullName: string; position: string }
const pending = ref<TransferRequest | null>(null)
const form = reactive({ date: todayJalali(), tracking: '', note: '' })
const holders = ref<Holder[]>([])
const signers = reactive<Record<string, boolean>>({})
const busy = ref(false)

async function start(r: TransferRequest) {
  message.value = null
  pending.value = r
  Object.assign(form, { date: todayJalali(), tracking: '', note: '' })
  for (const k of Object.keys(signers)) delete signers[k]
  // Owner's answer to Q57 and report no. 8: who signs the payment sheet, among the permission holders of «ثبت انتقال (خرج چک)».
  const h = await api.get<Holder[]>('/api/reference/permission-holders/for/ChequeTransfer')
  holders.value = h.ok ? h.value : []
}

async function record() {
  const r = pending.value
  if (!r?.cheque || busy.value) return
  const date = normaliseJalali(form.date)
  if (!date) return show('error', translate('FiscalDate.Invalid', props.locale))
  if (!form.tracking.trim()) return show('error', translate('Instrument.SayadTrackingRequired', props.locale))
  busy.value = true
  const res = await api.post<string>(`/api/cashflow/instruments/${r.cheque.instrumentId}/endorse`, {
    date, paymentRequestId: r.id, sayadTracking: form.tracking.trim(), note: form.note.trim() || null,
    signerIds: holders.value.filter(s => signers[s.id]).map(s => s.id),
  })
  busy.value = false
  if (!res.ok) return show('error', translate(res.code, props.locale))
  pending.value = null
  show('ok', t(`ثبت انتقال چک ${r.cheque.number} برای درخواست ${num(r.number)} ثبت شد؛ آخرین وضعیت چک «ثبت انتقال شد (خرج چک شد)» است. «برگ پرداخت» را از فهرست زیر چاپ کنید؛ سند آن در کارت چک (عملیات چک‌های دریافتی) تایید می‌شود.`,
    `Transfer of cheque ${r.cheque.number} for request ${r.number} recorded; the cheque is now "transferred". Print the payment sheet from the list below; its voucher is confirmed on the cheque card (Received cheque operations).`))
  await load()
}

// ---- the payment sheet («برگ پرداخت – رسید واگذاری چک») ----
const sheet = ref<TransferSheet | null>(null)
const sheetChequeId = ref('')
const logoUrl = companyLogoReader(props.apiBase, props.token)
async function printSheet(chequeId: string) {
  message.value = null
  const res = await loadTransferSheet(api, chequeId, logoUrl)
  if (!res.ok) return show('error', translate(res.code, props.locale))
  sheetChequeId.value = chequeId
  sheet.value = res.sheet
  await nextTick()
  await printSheetWhenReady()
}

onMounted(load)
watch(year, () => { pending.value = null; void load() })
</script>

<template>
  <div class="tr-form">
    <p v-if="message" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>

    <section class="tr-card">
      <header class="tr-card-head">
        <span class="tr-step" aria-hidden="true">{{ num(1) }}</span>
        <h3>{{ t('درخواست‌های تأییدشده که با خرج چک پرداخت می‌شوند', 'Approved requests paid by handing on a cheque') }}</h3>
        <span class="tr-pill">{{ num(waiting.length) }}</span>
      </header>
      <p v-if="loaded && !waiting.length" class="muted">{{ t('درخواست وجه تأییدشده‌ای با نوع پرداخت «ثبت انتقال (خرج چک)» در انتظار پرداخت نیست. چنین درخواستی در «درخواست وجه» برای یک چک دریافتیِ «ثبت صیادی شد» ثبت و تایید می‌شود.',
        'No approved payment request of the kind «ثبت انتقال (خرج چک)» is waiting. Such a request is written and approved under Payment requests for a received cheque that is registered in Sayad.') }}</p>
      <div v-else-if="waiting.length" class="tr-scroll">
        <table class="tr-table">
          <thead>
            <tr>
              <th>{{ t('درخواست', 'Request') }}</th><th>{{ t('ذینفع (گیرندهٔ چک)', 'Beneficiary (receiver)') }}</th><th>{{ t('بابت', 'Purpose') }}</th>
              <th>{{ t('چک', 'Cheque') }}</th><th>{{ t('مبلغ', 'Amount') }}</th><th>{{ t('آخرین وضعیت چک', 'Latest status of the cheque') }}</th><th />
            </tr>
          </thead>
          <tbody>
            <tr v-for="r in waiting" :key="r.id" :class="{ selected: pending?.id === r.id }">
              <td class="num">{{ num(r.number) }}<div class="muted small">{{ r.date }}</div></td>
              <td>{{ r.beneficiaryName }}<div class="muted small num">{{ r.beneficiaryDetailCode }}</div></td>
              <td>{{ r.purposeGroupName }}<div class="muted small">{{ r.purpose }}</div></td>
              <td><span class="num">{{ r.cheque?.number }}</span><div class="muted small">{{ [r.cheque?.bankName, r.cheque?.payerName].filter(Boolean).join(' – ') }}</div>
                <div v-if="r.cheque?.dueDate" class="muted small">{{ t('سررسید', 'due') }} {{ r.cheque.dueDate }}</div></td>
              <td class="num">{{ money(r.amount) }} <span class="muted small">{{ r.currency }}</span></td>
              <td>{{ stateName(chequeOf(r)) }}<div v-if="!canTransfer(r)" class="muted small">{{ waitsFor(r) }}</div></td>
              <td><button v-if="canTransfer(r)" type="button" class="tr-secondary" @click="start(r)">{{ t('ثبت انتقال', 'Record the transfer') }}</button></td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>

    <section v-if="pending" class="tr-card">
      <header class="tr-card-head">
        <span class="tr-step" aria-hidden="true">{{ num(2) }}</span>
        <h3>{{ t(`ثبت انتقال چک ${pending.cheque?.number} در سامانهٔ صیاد`, `Transfer of cheque ${pending.cheque?.number} in Sayad`) }}</h3>
      </header>
      <p class="muted small">{{ t(`به ${pending.beneficiaryName}، بابت درخواست ${num(pending.number)} – ${money(pending.amount)} ${pending.currency}. ابتدا انتقال را در سامانهٔ صیاد ثبت کنید و کد رهگیری آن را اینجا وارد کنید.`,
        `To ${pending.beneficiaryName}, for request ${pending.number} – ${money(pending.amount)} ${pending.currency}. Register the transfer in Sayad first and type its tracking code here.`) }}</p>
      <fieldset class="tr-fields">
        <label class="req">{{ t('تاریخ ثبت انتقال در سامانهٔ صیاد', 'Date of the transfer in Sayad') }} <DateInput v-model="form.date" placeholder="1405/09/08" :locale="locale" /></label>
        <label class="req">{{ t('کد رهگیری ثبت انتقال در صیاد', 'Sayad tracking code of the transfer') }} <input v-model="form.tracking" dir="ltr" maxlength="40" /></label>
        <label class="wide">{{ t('توضیحات', 'Note') }} <VoiceInput v-model="form.note" maxlength="500" :placeholder="t('اختیاری', 'Optional')" :locale="locale" /></label>
        <div class="tr-group wide3">
          <span>{{ t('امضاکنندگان برگ پرداخت (دارندگان مجوز «ثبت انتقال / خرج چک»)', 'Signers of the payment sheet (permission holders of the transfer)') }}</span>
          <div v-if="holders.length" class="tr-ticks">
            <label v-for="h in holders" :key="h.id"><input v-model="signers[h.id]" type="checkbox" /> {{ h.fullName }} <span class="muted small">{{ h.position }}</span></label>
          </div>
          <span v-else class="muted small">{{ t('در «اطلاعات پایه ← دارندگان مجوزها» کسی برای ثبت انتقال چک نقش ندارد؛ برگ پرداخت فقط با امضای تحویل‌دهنده و تحویل‌گیرنده چاپ می‌شود.',
            "Nobody holds a role in the transfer of a cheque (Basic Information → Permission holders); the sheet is printed with the two parties' signatures only.") }}</span>
        </div>
      </fieldset>
      <div class="tr-buttons">
        <button type="button" :disabled="busy" @click="record">{{ t('ثبت انتقال', 'Record the transfer') }}</button>
        <button type="button" class="tr-link" @click="pending = null">{{ t('انصراف', 'Cancel') }}</button>
      </div>
    </section>

    <section class="tr-card">
      <header class="tr-card-head">
        <span class="tr-step" aria-hidden="true">{{ num(pending ? 3 : 2) }}</span>
        <h3>{{ t('چک‌های منتقل‌شده (خرج‌شده) و برگ پرداخت', 'Cheques handed on and their payment sheets') }}</h3>
      </header>
      <p v-if="loaded && !done.length" class="muted">{{ t('هنوز چکی برای پرداخت درخواست وجه منتقل نشده است.', 'No cheque has been handed on to pay a request yet.') }}</p>
      <div v-else-if="done.length" class="tr-scroll">
        <table class="tr-table">
          <thead>
            <tr><th>{{ t('درخواست', 'Request') }}</th><th>{{ t('ذینفع (گیرندهٔ چک)', 'Beneficiary (receiver)') }}</th><th>{{ t('چک', 'Cheque') }}</th><th>{{ t('مبلغ', 'Amount') }}</th><th /></tr>
          </thead>
          <tbody>
            <tr v-for="r in done" :key="r.id">
              <td class="num">{{ num(r.number) }}</td>
              <td>{{ r.beneficiaryName }}</td>
              <td class="num">{{ r.cheque?.number }}</td>
              <td class="num">{{ money(r.amount) }} <span class="muted small">{{ r.currency }}</span></td>
              <td><button type="button" class="tr-link" @click="printSheet(r.cheque!.instrumentId)">{{ t('چاپ برگ پرداخت', 'Print payment sheet') }}</button></td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>

    <section v-if="sheet" class="tr-card">
      <div class="tr-buttons">
        <strong>{{ t('برگ پرداخت – رسید واگذاری چک', 'Payment sheet – handover receipt of the cheque') }}</strong>
        <button type="button" @click="printSheet(sheetChequeId)">{{ t('چاپ', 'Print') }}</button>
        <button type="button" class="tr-link" @click="sheet = null">{{ t('بستن', 'Close') }}</button>
      </div>
      <ChequeTransferPrint :sheet="sheet" :locale="locale" />
    </section>
  </div>
</template>

<style scoped src="@treasury/cashflow-ui/forms.css"></style>
