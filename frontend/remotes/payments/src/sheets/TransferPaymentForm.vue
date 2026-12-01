<script setup lang="ts">
/**
 * «نقل و انتقال» and «کارت به کارت» (owner's answer to QE11, 29 Nov 2026): an approved request to be paid by transfer or card to card is
 * paid from one of the company's bank accounts (the one named on the request unless another is chosen). A transfer goes by Paya, Satna,
 * Pol or an internal transfer to the Sheba or account on the request; card to card from one of the account's cards to the beneficiary's
 * card on the request. The bank's tracking number is entered; the account's balance is shown live and may not go below zero (QE2, QE3).
 * Voucher: Dr the purpose group (beneficiary) / Cr the bank account.
 * Owner's report no. 3 on the cloud treasury (30 Nov 2026), items 4 and 5: «بانک به کارت» is paid here too, from any of the company's bank
 * accounts to the beneficiary's card; the kind of transfer (Paya, Satna, Pol, internal) and the company's card of a card-to-card request
 * come from «نحوه پرداخت».
 */
import VoiceInput from '@treasury/ui-kit/VoiceInput.vue'
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { amountInWords, createApi, formatAmount, normaliseJalali, parseAmount, todayJalali, toLatinDigits, translate, type Locale } from '@treasury/ui-kit'
import AmountInput from '@treasury/ui-kit/AmountInput.vue'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'
import { useLookups } from '@treasury/cashflow-ui/lookups'
import VoucherTable, { type Voucher } from '@treasury/cashflow-ui/VoucherTable.vue'
import RequestPicker from './RequestPicker.vue'
import PaymentPrint from './PaymentPrint.vue'
import BalanceBar from './BalanceBar.vue'
import PaymentExtras, { type AdjustmentRow, type CollectiveRow } from './PaymentExtras.vue'
import { extrasBody, remainingOf, transferMethodNames, useApproved, type PaymentSheet } from './payments'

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

const requestId = ref(props.requestId)
const request = computed(() => A.approved.value.find(r => r.id === requestId.value) ?? null)
const card = computed(() => request.value?.method === 'CardToCard')
/** «بانک به کارت»: to the beneficiary's card, from any bank account, no company card. */
const bankToCard = computed(() => request.value?.method === 'BankToCard')
const date = ref(todayJalali())
const accountId = ref('')
const method = ref('Paya')
const tracking = ref('')
const destination = ref('')
const sourceCard = ref('')
const amount = ref('')
const rate = ref('')
const note = ref('')
const refTitle = (id: string | null | undefined) => L.references.value.find(r => r.id === id)?.name ?? ''
const group = computed(() => L.groups.value.find(g => g.id === request.value?.purposeGroupId))
const department = (id: string | null) => L.departments.value.find(d => d.id === id)?.name ?? ''
const account = computed(() => L.bankAccounts.value.find(a => a.id === accountId.value))
/** Card to card is paid from an account with a bank card (as on the receipt side, owner 18 Nov 2026). */
const accountChoices = computed<Choice[]>(() => L.bankAccounts.value
  .filter(a => (a.isActive && (!request.value || a.currencyCode === request.value.currency) && (!card.value || (a.cards?.length ?? 0) > 0)) || a.id === accountId.value)
  .map(a => ({ value: a.id, label: L.accountTitle(a), hint: a.currencyCode, muted: !a.isActive })))
const methodChoices = computed<Choice[]>(() => Object.keys(transferMethodNames)
  .filter(k => k !== 'CashDeskToCard' && (card.value ? k === 'CardToCard' : bankToCard.value ? k === 'BankToCard' : k !== 'CardToCard' && k !== 'BankToCard'))
  .map(k => ({ value: k, label: pick(transferMethodNames, k) })))
const cardChoices = computed<Choice[]>(() => (account.value?.cards ?? []).map(c => ({ value: c.number, label: c.number, hint: c.holderName ?? '' })))
const foreign = computed(() => !!request.value && request.value.currency !== 'IRR')
const destinationLabel = computed(() => card.value || bankToCard.value ? t('شمارهٔ کارت ذینفع (۱۶ رقم)', "Beneficiary's card (16 digits)")
  : method.value === 'Internal' ? t('شمارهٔ حساب ذینفع (همان بانک)', "Beneficiary's account (same bank)") : t('شبای ذینفع (IR و ۲۴ رقم)', "Beneficiary's Sheba (IR and 24 digits)"))

function fill() {
  const r = request.value
  collective.value = []; hasCollective.value = !!request.value?.hasMainBeneficiaries
  adjustments.value = []
  amount.value = r ? String(remainingOf(r)) : ''
  method.value = r?.method === 'CardToCard' ? 'CardToCard' : r?.method === 'BankToCard' ? 'BankToCard' : r?.transferKind ?? 'Paya'
  destination.value = (r?.method === 'CardToCard' || r?.method === 'BankToCard' ? r.cardNumber : r?.transferAccount) ?? ''
  tracking.value = ''
  // The bank account named on the request («پرداخت از حساب بانکی»), when there is one.
  if (r?.payFromKind === 'BankAccount' && r.payFromId) accountId.value = r.payFromId
  else if (!accountChoices.value.some(c => c.value === accountId.value)) accountId.value = accountChoices.value[0]?.value ?? ''
}
watch(request, fill)
watch(accountId, () => {
  // The company's card chosen in «نحوه پرداخت» when it is on this account, else the account's first card.
  const chosen = request.value?.sourceCard
  sourceCard.value = chosen && account.value?.cards?.some(c => c.number === chosen) ? chosen : account.value?.cards?.[0]?.number ?? ''
})

function body(): { body: Record<string, unknown> } | { error: string } {
  if (!request.value) return { error: 'Payment.RequestRequired' }
  if (hasCollective.value && !collective.value.length) return { error: 'Payment.CollectiveRequired' }
  if (!normaliseJalali(date.value)) return { error: 'FiscalDate.Invalid' }
  if (!accountId.value) return { error: 'Payment.BankAccountNotFound' }
  if (parseAmount(amount.value) === null) return { error: 'Money.NotPositive' }
  if (foreign.value && !(parseAmount(rate.value) ?? 0)) return { error: 'Money.RateRequired' }
  if (!destination.value.trim()) return { error: 'Payment.DestinationRequired' }
  return {
    body: {
      ...extrasBody(collective.value, adjustments.value, parseAmount),
      paymentRequestId: request.value.id, date: normaliseJalali(date.value), bankAccountId: accountId.value, method: method.value,
      trackingNumber: toLatinDigits(tracking.value.trim()), destination: toLatinDigits(destination.value.trim()),
      sourceCardNumber: card.value && sourceCard.value ? toLatinDigits(sourceCard.value) : null, amount: parseAmount(amount.value),
      rateToRial: foreign.value ? parseAmount(rate.value) : null, note: note.value.trim() || null,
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
watch([requestId, date, accountId, method, destination, amount, rate, collective, adjustments], () => { clearTimeout(timer); timer = setTimeout(refreshPreview, 400) }, { deep: true })
async function refreshPreview() {
  const mine = ++run
  const req = body()
  if ('error' in req) { preview.value = null; previewHint.value = translate(req.error, props.locale); return }
  // The tracking number is typed after the transfer is made at the bank; the voucher is shown before it.
  const r = await api.post<Voucher>('/api/cashflow/payments/transfer/voucher-preview', { ...req.body, trackingNumber: (req.body.trackingNumber as string) || '—' })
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
  if (!tracking.value.trim()) { message.value = { kind: 'error', text: translate('Payment.TrackingNumberRequired', props.locale) }; return }
  saving.value = true
  try {
    const r = await api.post<string>('/api/cashflow/payments/transfer', req.body)
    if (!r.ok) { message.value = { kind: 'error', text: translate(r.code, props.locale) }; return }
    const got = await api.get<PaymentSheet>(`/api/cashflow/payments/${r.value}`)
    saved.value = got.ok ? got.value : null
    printing.value = false
    message.value = { kind: 'ok', text: t(`برگ پرداخت انتقال وجه شمارهٔ ${got.ok ? num(got.value.number) : ''} ثبت شد.`, `Transfer payment sheet no. ${got.ok ? got.value.number : ''} saved.`) }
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
  if (request.value) fill()
})
</script>

<template>
  <form class="tr-form" @keydown="onKey" @submit.prevent="save()">
    <RequestPicker v-model="requestId" :requests="A.ofKind('Transfer')" :locale="locale" :department-name="department"
                   :ref-titles="[refTitle(group?.reference1Id), refTitle(group?.reference2Id)]" />

    <fieldset>
      <legend>{{ card ? t('برگ پرداخت کارت به کارت', 'Card-to-card payment sheet') : t('برگ پرداخت نقل و انتقال', 'Transfer payment sheet') }}</legend>
      <label>{{ t('شماره برگ پرداخت', 'Sheet no.') }} <span class="tr-box">{{ t('خودکار – پس از ثبت', 'Given when saved') }}</span></label>
      <label class="req">{{ t('تاریخ پرداخت', 'Payment date') }} <input v-model="date" dir="ltr" placeholder="1405/09/08" /></label>
      <label class="req">{{ t('روش انتقال', 'Method') }}
        <SearchSelect v-model="method" :options="methodChoices" required :aria-label="t('روش انتقال', 'Method')" /></label>
      <label class="wide">{{ t('پرداخت از حساب بانکی', 'Paid from (bank account)') }}
        <SearchSelect v-model="accountId" :options="accountChoices" required :aria-label="t('حساب بانکی', 'Bank account')"
                      :none-text="card ? t('حساب فعالی با کارت بانکی در ارز درخواست تعریف نشده است', 'No active account with a bank card in the request currency')
                        : t('حساب بانکی فعال در ارز درخواست تعریف نشده است', 'No active bank account in the request currency')" /></label>
      <label v-if="card">{{ t('از کارت شرکت', "From the company's card") }}
        <SearchSelect v-model="sourceCard" :options="cardChoices" :empty-label="t('انتخاب نشده', 'Not chosen')" :aria-label="t('کارت شرکت', 'Company card')" /></label>
      <label class="req wide">{{ destinationLabel }} <input v-model="destination" dir="ltr" maxlength="40" :aria-label="destinationLabel" /></label>
      <label class="req">{{ t('کد پیگیری بانک', "Bank's tracking number") }} <input v-model="tracking" dir="ltr" maxlength="40" :aria-label="t('کد پیگیری بانک', 'Tracking number')" /></label>
      <label class="req">{{ t('مبلغ', 'Amount') }} <AmountInput v-model="amount" :decimals="foreign ? 2 : 0" :aria-label="t('مبلغ', 'Amount')" /></label>
      <label v-if="foreign" class="req">{{ t('نرخ ارز', 'Rate') }} <AmountInput v-model="rate" :decimals="0" :aria-label="t('نرخ ارز', 'Rate')" /></label>
      <label>{{ t('نوع ارز', 'Currency') }} <span class="tr-box">{{ request?.currency ?? account?.currencyCode ?? 'IRR' }}</span></label>
      <label class="wide3">{{ t('مبلغ به حروف', 'In words') }} <span class="tr-box">{{ amountInWords(parseAmount(amount) ?? 0) }} {{ foreign ? request?.currency : t('ریال', 'Rial') }}</span></label>
      <label class="wide3">{{ t('توضیحات', 'Remarks') }} <VoiceInput v-model="note" multiline rows="2" maxlength="500" :locale="locale" /></label>
    </fieldset>
    <PaymentExtras v-if="request" v-model:collective="collective" v-model:adjustments="adjustments" :locale="locale" v-model:has-collective="hasCollective" :beneficiaries="L.beneficiaries.value" :api-base="apiBase" :token="token" @added="L.load()"
                   :total="parseAmount(amount) ?? 0" :groups="L.groups.value" :ledger="L.ledger.value" />
    <BalanceBar :api="api" kind="BankAccount" :account-id="accountId" :title="account ? L.accountTitle(account) : ''" :amount="parseAmount(amount) ?? 0"
                :currency="account?.currencyCode" :locale="locale" :refresh-key="savedCount" />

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
    <PaymentPrint v-if="saved && printing" :api="api" :api-base="apiBase" :sheet="saved" :locale="locale" :department-name="department(saved.departmentId)" />
  </form>
</template>

<style scoped src="@treasury/cashflow-ui/forms.css"></style>
