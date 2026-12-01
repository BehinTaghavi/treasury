<script setup lang="ts">
/**
 * «پرداخت نقدی از صندوق» (new-version manual «پرداخت نقدی»): an approved request to be paid in cash is chosen; its details are carried to
 * the sheet, and the person paying only chooses the cash desk ("پرداخت کننده تنها لازم است صندوق مربوط را … انتخاب نماید"). The amount is
 * what remains of the request and may be lowered for a part payment. The date is today's and may be moved back no earlier than the last
 * cash payment sheet and the request; the time is the computer's. Voucher: Dr the purpose group (beneficiary) / Cr the cash desk (holder).
 * Owner's report no. 3 on the cloud treasury (30 Nov 2026), items 4 and 5: a «صندوق به کارت» request is paid here too — the cash goes into
 * the beneficiary's card (from the request), with the bank's tracking number of the deposit.
 */
import VoiceInput from '@treasury/ui-kit/VoiceInput.vue'
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { amountInWords, cardNumberHint, createApi, formatAmount, normaliseJalali, parseAmount, todayJalali, toLatinDigits, translate, type Locale } from '@treasury/ui-kit'
import AmountInput from '@treasury/ui-kit/AmountInput.vue'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'
import { useLookups } from '@treasury/cashflow-ui/lookups'
import VoucherTable, { type Voucher } from '@treasury/cashflow-ui/VoucherTable.vue'
import RequestPicker from './RequestPicker.vue'
import PaymentPrint from './PaymentPrint.vue'
import BalanceBar from './BalanceBar.vue'
import PaymentExtras, { type AdjustmentRow, type CollectiveRow } from './PaymentExtras.vue'
import { remainingOf, useApproved, type PaymentSheet, extrasBody } from './payments'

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
const deskId = ref('')
const amount = ref('')
const rate = ref('')
const note = ref('')
/** «صندوق به کارت»: the beneficiary's card and the bank's tracking number of the deposit. */
const toCard = computed(() => request.value?.method === 'CashDeskToCard')
const cardNumber = ref('')
const tracking = ref('')
const refTitle = (id: string | null | undefined) => L.references.value.find(r => r.id === id)?.name ?? ''
const group = computed(() => L.groups.value.find(g => g.id === request.value?.purposeGroupId))
const department = (id: string | null) => L.departments.value.find(d => d.id === id)?.name ?? ''
const deskChoices = computed<Choice[]>(() => L.desks.value.filter(d => d.isActive && (!request.value || d.currencyCode === request.value.currency))
  .map(d => ({ value: d.id, label: d.name, hint: d.currencyCode })))
const desk = computed(() => L.desks.value.find(d => d.id === deskId.value))
const foreign = computed(() => !!request.value && request.value.currency !== 'IRR')
watch(request, r => {
  collective.value = []; hasCollective.value = !!request.value?.hasMainBeneficiaries
  adjustments.value = []
  amount.value = r ? String(remainingOf(r)) : ''
  cardNumber.value = r?.method === 'CashDeskToCard' ? r.cardNumber ?? '' : ''
  tracking.value = ''
  // The cash desk named on the request («پرداخت از حساب بانکی / صندوق»), when there is one.
  if (r?.payFromKind === 'CashDesk' && r.payFromId) deskId.value = r.payFromId
  else if (r && !deskChoices.value.some(c => c.value === deskId.value)) deskId.value = deskChoices.value[0]?.value ?? ''
})

function body(): { body: Record<string, unknown> } | { error: string } {
  if (!request.value) return { error: 'Payment.RequestRequired' }
  if (hasCollective.value && !collective.value.length) return { error: 'Payment.CollectiveRequired' }
  if (!normaliseJalali(date.value)) return { error: 'FiscalDate.Invalid' }
  if (!deskId.value) return { error: 'Payment.CashDeskRequired' }
  if (parseAmount(amount.value) === null) return { error: 'Money.NotPositive' }
  if (foreign.value && !(parseAmount(rate.value) ?? 0)) return { error: 'Money.RateRequired' }
  if (toCard.value && !cardNumber.value.trim()) return { error: 'Payment.DestinationRequired' }
  return {
    body: {
      ...extrasBody(collective.value, adjustments.value, parseAmount),
      paymentRequestId: request.value.id, date: normaliseJalali(date.value), cashDeskId: deskId.value, amount: parseAmount(amount.value),
      rateToRial: foreign.value ? parseAmount(rate.value) : null, note: note.value.trim() || null,
      cardNumber: toCard.value ? toLatinDigits(cardNumber.value.trim()) : null, trackingNumber: toCard.value ? toLatinDigits(tracking.value.trim()) : null,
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
watch([requestId, date, deskId, amount, rate, collective, adjustments, cardNumber], () => { clearTimeout(timer); timer = setTimeout(refreshPreview, 400) }, { deep: true })
async function refreshPreview() {
  const mine = ++run
  const req = body()
  if ('error' in req) { preview.value = null; previewHint.value = translate(req.error, props.locale); return }
  // The tracking number of a deposit to a card is typed after it is made; the voucher is shown before it.
  const r = await api.post<Voucher>('/api/cashflow/payments/cash/voucher-preview', toCard.value ? { ...req.body, trackingNumber: (req.body.trackingNumber as string) || '—' } : req.body)
  if (mine !== run) return
  preview.value = r.ok ? r.value : null
  previewHint.value = r.ok ? '' : translate(r.code, props.locale)
}

const saving = ref(false)
const savedCount = ref(0)
const message = ref<{ kind: 'error' | 'ok'; text: string } | null>(null)
const saved = ref<PaymentSheet | null>(null)
const printing = ref(false)
async function save(thenPrint = false) {
  message.value = null
  const req = body()
  if ('error' in req) { message.value = { kind: 'error', text: translate(req.error, props.locale) }; return }
  saving.value = true
  try {
    const r = await api.post<string>('/api/cashflow/payments/cash', req.body)
    if (!r.ok) { message.value = { kind: 'error', text: translate(r.code, props.locale) }; return }
    const got = await api.get<PaymentSheet>(`/api/cashflow/payments/${r.value}`)
    saved.value = got.ok ? got.value : null
    printing.value = false
    message.value = { kind: 'ok', text: t(`برگ پرداخت نقدی شمارهٔ ${got.ok ? num(got.value.number) : ''} ثبت شد.`, `Cash payment sheet no. ${got.ok ? got.value.number : ''} saved.`) }
    emit('saved', r.value)
    savedCount.value++
    requestId.value = ''
    note.value = ''
    await A.load(year.value)
    if (thenPrint && saved.value) await print()
  } finally {
    saving.value = false
  }
}
async function print() { printing.value = true; await nextTick(); window.print() }
function onKey(e: KeyboardEvent) { if (e.key === 'Enter' && e.ctrlKey) { e.preventDefault(); void save() } }
onMounted(async () => {
  await Promise.all([L.load(), A.load(year.value)])
  if (request.value) { amount.value = String(remainingOf(request.value)); deskId.value = request.value.payFromKind === 'CashDesk' ? request.value.payFromId ?? '' : deskChoices.value[0]?.value ?? '' }
})
</script>

<template>
  <form class="tr-form" @keydown="onKey" @submit.prevent="save()">
    <RequestPicker v-model="requestId" :requests="A.ofKind('Cash')" :locale="locale" :department-name="department"
                   :ref-titles="[refTitle(group?.reference1Id), refTitle(group?.reference2Id)]" />

    <fieldset>
      <legend>{{ t('برگ پرداخت نقدی', 'Cash payment sheet') }}</legend>
      <label>{{ t('شماره سریال برگ پرداخت نقدی', 'Sheet no.') }} <span class="tr-box">{{ t('خودکار – پس از ثبت', 'Given when saved') }}</span></label>
      <label class="req">{{ t('تاریخ پرداخت', 'Payment date') }} <input v-model="date" dir="ltr" placeholder="1405/09/08" /></label>
      <label>{{ t('ساعت پرداخت', 'Time') }} <span class="tr-box">{{ t('ساعت کامپیوتر هنگام ثبت', "The computer's time when saved") }}</span></label>
      <label class="wide">{{ t('پرداخت نقدی از محل (صندوق)', 'Paid from (cash desk)') }}
        <SearchSelect v-model="deskId" :options="deskChoices" required :aria-label="t('صندوق', 'Cash desk')"
                      :none-text="t('صندوق فعال در ارز درخواست تعریف نشده است', 'No active cash desk in the request currency')" />
      </label>
      <label>{{ t('معین بستانکار (صندوق)', 'Credit account (cash desk)') }}
        <span class="tr-box num">{{ preview?.lines.find(l => !l.isDebit)?.accountCode ?? '—' }} {{ L.accountName(preview?.lines.find(l => !l.isDebit)?.accountCode ?? '') ?? '' }}</span></label>
      <label>{{ t('تفصیل بستانکار (صندوقدار)', 'Credit detail (holder)') }} <span class="tr-box num">{{ preview?.lines.find(l => !l.isDebit)?.detailCode ?? '—' }}</span></label>
      <label class="req">{{ t('مبلغ', 'Amount') }} <AmountInput v-model="amount" :decimals="foreign ? 2 : 0" :aria-label="t('مبلغ', 'Amount')" /></label>
      <template v-if="toCard">
        <label class="req">{{ t('واریز به شمارهٔ کارت ذینفع', "Paid into the beneficiary's card") }}
          <input v-model="cardNumber" dir="ltr" inputmode="numeric" maxlength="19" />
          <small v-if="cardNumberHint(cardNumber, locale)" :class="cardNumberHint(cardNumber, locale)!.bad ? 'tr-missing' : 'muted'">{{ cardNumberHint(cardNumber, locale)!.text }}</small>
        </label>
        <label class="req">{{ t('شمارهٔ پیگیری واریز', 'Tracking number of the deposit') }} <input v-model="tracking" dir="ltr" maxlength="40" /></label>
      </template>
      <label v-if="foreign" class="req">{{ t('نرخ ارز', 'Rate') }} <AmountInput v-model="rate" :decimals="0" :aria-label="t('نرخ ارز', 'Rate')" /></label>
      <label>{{ t('نوع ارز', 'Currency') }} <span class="tr-box">{{ request?.currency ?? desk?.currencyCode ?? 'IRR' }}</span></label>
      <label class="wide3">{{ t('مبلغ به حروف', 'In words') }} <span class="tr-box">{{ amountInWords(parseAmount(amount) ?? 0) }} {{ foreign ? request?.currency : t('ریال', 'Rial') }}</span></label>
      <label class="wide3">{{ t('توضیحات', 'Remarks') }} <VoiceInput v-model="note" multiline rows="2" maxlength="500" :locale="locale" /></label>
    </fieldset>
    <PaymentExtras v-if="request" v-model:collective="collective" v-model:adjustments="adjustments" :locale="locale" v-model:has-collective="hasCollective" :beneficiaries="L.beneficiaries.value" :api-base="apiBase" :token="token" @added="L.load()"
                   :total="parseAmount(amount) ?? 0" :groups="L.groups.value" :ledger="L.ledger.value" />
    <BalanceBar :api="api" kind="CashDesk" :account-id="deskId" :title="desk?.name" :amount="parseAmount(amount) ?? 0" :currency="desk?.currencyCode"
                :locale="locale" :refresh-key="savedCount" />

    <div class="tr-buttons">
      <strong v-if="request">{{ t('مبلغ:', 'Amount:') }} <span class="num">{{ money(parseAmount(amount) ?? 0) }}</span></strong>
      <button type="submit" :disabled="saving">{{ t('ثبت پرداخت (Ctrl+Enter)', 'Save payment (Ctrl+Enter)') }}</button>
      <button type="button" class="tr-secondary" :disabled="saving" @click="save(true)">{{ t('ثبت و چاپ برگ پرداخت', 'Save and print') }}</button>
      <button v-if="saved" type="button" class="tr-secondary" @click="print">{{ t(`چاپ برگ پرداخت شمارهٔ ${num(saved.number)}`, `Print sheet no. ${saved.number}`) }}</button>
    </div>
    <p v-if="message" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>
    <VoucherTable v-if="preview" :voucher="preview" :locale="locale" :account-name="L.accountName" />
    <p v-else class="muted small">{{ t('سند حسابداری این پرداخت پس از تکمیل فرم اینجا نمایش داده می‌شود.', 'The voucher of this payment is shown here once the form is filled in.') }}
      <template v-if="previewHint"> ({{ previewHint }})</template></p>
    <PaymentPrint v-if="saved && printing" :api="api" :api-base="apiBase" :sheet="saved" :locale="locale"
                  :desk-name="L.desks.value.find(d => d.id === saved!.cashDeskId)?.name ?? ''" :department-name="department(saved.departmentId)" />
  </form>
</template>

<style scoped src="@treasury/cashflow-ui/forms.css"></style>
