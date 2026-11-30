<script setup lang="ts">
/**
 * Payment requests of a fiscal year, in one of four lists (owner, 29 Nov 2026):
 * - `method`: registered by requesters and waiting for the treasurer, who opens each one with «تعیین نحوه پرداخت»;
 * - `pending`: «فهرست درخواستهای وجه در حال تایید», where a person allowed to approve presses «تایید»;
 * - `approved`: «فهرست درخواست وجه های تایید شده جهت پرداخت», the requests treasury is to pay, sorted by payment method and then
 *   priority (manual), or by priority alone; the approval can be taken back while nothing is paid;
 * - `returned`: returned by the treasurer to the requester with the reason (QR4), to be corrected and registered again;
 * - `all`: every request, with a choice of state.
 * A request that is not paid is cancelled («ابطال») with a reason; one not yet approved is returned («عودت») with a reason.
 */
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { createApi, formatAmount, searchKey, todayJalali, translate, type Locale } from '@treasury/ui-kit'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'
import { methods, stateNames, useLookups } from './lookups'
import { openFile, sizeText, type RequestFile } from './files'

interface Request {
  id: string; number: number; date: string; requesterName: string; beneficiaryName: string; beneficiaryDetailCode: string; purposeGroupName: string
  purpose: string; reference1: string | null; amount: number; currency: string; method: string | null; priority: number; transferAccount: string | null
  cardNumber: string | null; payFromKind: string | null; payFromId: string | null; dueDate: string | null; hasMainBeneficiaries: boolean
  attachments: number; note: string | null; state: string; recordedBy: string; approvedBy: string | null; cancelReason: string | null; version: number
  files: RequestFile[] | null
  paymentSetBy: string | null; returnReason: string | null; returnedBy: string | null
  paidAmount: number; payments: { key: string; kind: string; reference: string | null; amount: number; date: string; userId: string }[] | null
}

type Mode = 'all' | 'method' | 'pending' | 'approved' | 'returned'
const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; fiscalYear?: number; mode?: Mode }>(),
  { apiBase: '', locale: 'fa', token: undefined, fiscalYear: undefined, mode: 'all' })
/** `payment` is true when the treasurer opens the request to set its payment method. */
const emit = defineEmits<{ edit: [id: string, payment: boolean] }>()
const fixedState: Record<Mode, string> = { all: '', method: 'Registered', pending: 'PendingApproval', approved: 'Approved', returned: 'Returned' }
const approved = computed(() => props.mode === 'approved')
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)
const fa = computed(() => props.locale === 'fa')
const money = (n: number) => formatAmount(n, props.locale)
const num = (n: number) => (fa.value ? n.toLocaleString('fa-IR', { useGrouping: false }) : String(n))
const L = useLookups(api)

const thisYear = Number(todayJalali().slice(0, 4))
const year = ref(String(props.fiscalYear ?? thisYear))
const yearChoices = computed<Choice[]>(() => Array.from({ length: 6 }, (_, i) => thisYear - 4 + i).map(y => ({ value: String(y), label: num(y) })))
const state = ref('')
const stateChoices = computed<Choice[]>(() => Object.entries(stateNames).map(([value, [f, e]]) => ({ value, label: fa.value ? f : e })))
const order = ref('method')
const orderChoices = computed<Choice[]>(() => [
  { value: 'method', label: t('نوع پرداخت، سپس اولویت', 'Payment method, then priority') },
  { value: 'priority', label: t('اولویت', 'Priority') },
])
const methodName = (m: string | null) => {
  if (!m) return t('تعیین نشده', 'not set')
  const x = methods.find(y => y.value === m)
  return x ? (fa.value ? x.fa : x.en) : m
}
const stateName = (s: string) => (stateNames[s] ? (fa.value ? stateNames[s][0] : stateNames[s][1]) : s)

const requests = ref<Request[]>([])
const search = ref('')
const selected = ref<Request | null>(null)
const message = ref<{ kind: 'error' | 'ok'; text: string } | null>(null)
const show = (kind: 'error' | 'ok', text: string) => { message.value = { kind, text } }
const emptyText = computed(() => ({
  all: t('درخواستی ثبت نشده است.', 'No requests.'),
  method: t('درخواستی در انتظار تعیین نحوهٔ پرداخت نیست.', 'No request waits for its payment method.'),
  pending: t('درخواستی در حال تایید نیست.', 'No request is pending approval.'),
  approved: t('درخواست تایید شده‌ای برای پرداخت نیست.', 'No approved request to pay.'),
  returned: t('درخواست عودت‌شده‌ای نیست.', 'No request is returned to its requester.'),
})[props.mode])

const shown = computed(() => {
  const key = searchKey(search.value)
  let list = key
    ? requests.value.filter(r => searchKey(`${r.number} ${r.requesterName} ${r.beneficiaryName} ${r.beneficiaryDetailCode} ${r.purpose} ${r.purposeGroupName} ${r.reference1 ?? ''}`).includes(key))
    : requests.value
  if (approved.value && order.value === 'priority') list = [...list].sort((a, b) => a.priority - b.priority || a.number - b.number)
  return list
})
const totals = computed(() => {
  const by = new Map<string, number>()
  for (const r of shown.value) if (r.state !== 'Cancelled') by.set(r.currency, (by.get(r.currency) ?? 0) + r.amount)
  return [...by.entries()]
})

function payFromName(r: Request) {
  if (!r.payFromId) return ''
  if (r.payFromKind === 'CashDesk') return L.desks.value.find(d => d.id === r.payFromId)?.name ?? ''
  const a = L.bankAccounts.value.find(x => x.id === r.payFromId)
  return a ? L.accountTitle(a) : ''
}

async function load() {
  const q = new URLSearchParams({ year: year.value })
  const s = fixedState[props.mode] || state.value
  if (s) q.set('state', s)
  const r = await api.get<Request[]>(`/api/requests/payment-requests?${q}`)
  if (r.ok) {
    requests.value = r.value
    if (selected.value) selected.value = r.value.find(x => x.id === selected.value!.id) ?? null
  } else show('error', translate(r.code, props.locale))
}

/** Cancelling («ابطال») or returning to the requester («عودت», QR4) asks for the reason first. */
const cancel = reactive({ open: false, reason: '', what: 'cancel' as 'cancel' | 'return' })
function ask(what: 'cancel' | 'return') { Object.assign(cancel, { open: true, reason: '', what }) }
async function change(r: Request, what: 'approve' | 'withdraw-approval' | 'cancel' | 'return') {
  const withReason = what === 'cancel' || what === 'return'
  const res = await api.post<string>(`/api/requests/payment-requests/${r.id}/${what}`, { version: r.version, reason: withReason ? cancel.reason : null })
  if (!res.ok) return show('error', translate(res.code, props.locale))
  if (withReason) Object.assign(cancel, { open: false, reason: '' })
  show('ok', what === 'approve' ? t(`درخواست شمارهٔ ${num(r.number)} تایید شد و به فهرست تایید شده جهت پرداخت رفت.`, `Request no. ${r.number} approved for payment.`)
    : what === 'cancel' ? t(`درخواست شمارهٔ ${num(r.number)} ابطال شد.`, `Request no. ${r.number} cancelled.`)
    : what === 'return' ? t(`درخواست شمارهٔ ${num(r.number)} با ذکر علت به درخواست کننده عودت شد.`, `Request no. ${r.number} returned to the requester.`)
    : t(`تایید درخواست شمارهٔ ${num(r.number)} برداشته شد و درخواست به فهرست «در حال تایید» برگشت.`, `Approval of request no. ${r.number} withdrawn; it is pending approval again.`))
  await load()
}

defineExpose({ load })
watch([year, state], () => { selected.value = null; void load() })
onMounted(async () => { await L.load(); await load() })
</script>

<template>
  <div>
    <div class="tr-buttons">
      <label style="width: 9rem">{{ t('سال مالی', 'Fiscal year') }}
        <SearchSelect v-model="year" :options="yearChoices" :aria-label="t('سال مالی', 'Fiscal year')" />
      </label>
      <label v-if="mode === 'all'" style="width: 13rem">{{ t('وضعیت', 'State') }}
        <SearchSelect v-model="state" :options="stateChoices" :empty-label="t('همه', 'All')" :aria-label="t('وضعیت', 'State')" />
      </label>
      <label v-else-if="approved" style="width: 15rem">{{ t('مرتب‌سازی', 'Sort by') }}
        <SearchSelect v-model="order" :options="orderChoices" :aria-label="t('مرتب‌سازی', 'Sort by')" />
      </label>
      <label style="flex: 1; min-width: 14rem">{{ t('جستجو (شماره، درخواست کننده، ذینفع، بابت)', 'Search (number, requester, beneficiary, purpose)') }}
        <input v-model="search" />
      </label>
    </div>
    <p v-if="message" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>

    <div class="tr-scroll">
      <table class="tr-table">
        <thead>
          <tr>
            <th>{{ t('شماره', 'No.') }}</th><th>{{ t('تاریخ', 'Date') }}</th><th>{{ t('درخواست کننده', 'Requester') }}</th><th>{{ t('ذینفع', 'Beneficiary') }}</th>
            <th>{{ t('بابت', 'Purpose') }}</th><th>{{ t('نوع پرداخت', 'Method') }}</th><th>{{ t('مبلغ', 'Amount') }}</th><th>{{ t('اولویت', 'Priority') }}</th>
            <th>{{ t('وضعیت', 'State') }}</th><th />
          </tr>
        </thead>
        <tbody>
          <tr v-for="r in shown" :key="r.id" :class="['clickable', { cancelled: r.state === 'Cancelled', selected: selected?.id === r.id }]" @click="selected = r">
            <td class="num">{{ num(r.number) }}</td>
            <td class="num">{{ r.date }}</td>
            <td>{{ r.requesterName }}</td>
            <td>{{ r.beneficiaryName }} <span class="muted small">{{ r.beneficiaryDetailCode }}</span></td>
            <td>{{ r.purpose }} <span class="muted small">{{ r.purposeGroupName }}</span> <span v-if="r.files?.length" class="tr-tag" :title="t('تصاویر ضمائم', 'Scans')">📎 {{ num(r.files.length) }}</span></td>
            <td :class="{ muted: !r.method }">{{ methodName(r.method) }}</td>
            <td class="num">{{ money(r.amount) }} <span v-if="r.currency !== 'IRR'">{{ r.currency }}</span>
              <div v-if="r.paidAmount && r.state !== 'Paid'" class="muted small">{{ t(`پرداخت‌شده ${money(r.paidAmount)} – مانده ${money(r.amount - r.paidAmount)}`, `paid ${money(r.paidAmount)} – left ${money(r.amount - r.paidAmount)}`) }}</div></td>
            <td class="num">{{ num(r.priority) }}</td>
            <td><span :class="['tr-tag', r.state === 'Approved' ? 'current' : r.state === 'Cancelled' ? 'cancelled' : r.state === 'Registered' ? 'later' : '']">{{ stateName(r.state) }}</span></td>
            <td class="tr-actions" @click.stop>
              <button v-if="r.state === 'Registered'" type="button" class="tr-link" @click="emit('edit', r.id, true)">{{ t('تعیین نحوه پرداخت', 'Set payment method') }}</button>
              <button v-if="r.state === 'Registered' || r.state === 'PendingApproval' || r.state === 'Returned'" type="button" class="tr-link" @click="emit('edit', r.id, false)">{{ t('اصلاح', 'Correct') }}</button>
              <button v-if="r.state === 'PendingApproval'" type="button" class="tr-link" @click="change(r, 'approve')">{{ t('تایید', 'Approve') }}</button>
              <button v-if="r.state === 'Approved' && !r.paidAmount" type="button" class="tr-link" @click="change(r, 'withdraw-approval')">{{ t('برداشتن تایید', 'Withdraw approval') }}</button>
            </td>
          </tr>
          <tr v-if="!shown.length"><td colspan="10" class="muted">{{ emptyText }}</td></tr>
        </tbody>
        <tfoot v-if="totals.length">
          <tr><td colspan="6"><strong>{{ t('جمع (بدون ابطال‌شده‌ها)', 'Total (without cancelled)') }}</strong></td>
            <td class="num" colspan="4"><strong v-for="[c, s] in totals" :key="c" style="margin-inline-end: 1rem">{{ money(s) }} {{ c === 'IRR' ? t('ریال', 'Rial') : c }}</strong></td></tr>
        </tfoot>
      </table>
    </div>

    <section v-if="selected" style="margin-top: 1.25rem">
      <h3>{{ t(`درخواست وجه شمارهٔ ${num(selected.number)}`, `Payment request no. ${selected.number}`) }} <span class="tr-tag">{{ stateName(selected.state) }}</span></h3>
      <p class="small">
        {{ t('ثبت', 'By') }}: {{ selected.recordedBy }}<template v-if="selected.paymentSetBy"> · {{ t('نحوهٔ پرداخت', 'Payment method by') }}: {{ selected.paymentSetBy }}</template><template v-if="selected.approvedBy"> · {{ t('تایید', 'Approved by') }}: {{ selected.approvedBy }}</template>
        <template v-if="selected.reference1"> · {{ selected.reference1 }}</template>
        <template v-if="selected.dueDate"> · {{ t('سررسید', 'Due') }}: <span class="num">{{ selected.dueDate }}</span></template>
        <template v-if="selected.transferAccount"> · {{ t('به حساب', 'To account') }}: <span dir="ltr">{{ selected.transferAccount }}</span></template>
        <template v-if="selected.cardNumber"> · {{ t('به کارت', 'To card') }}: <span dir="ltr">{{ selected.cardNumber }}</span></template>
        <template v-if="payFromName(selected)"> · {{ t('پرداخت از', 'Pay from') }}: {{ payFromName(selected) }}</template>
        <template v-if="selected.hasMainBeneficiaries"> · {{ t('پرداخت جمعی دارد', 'Paid on to main beneficiaries') }}</template>
        <template v-if="selected.attachments"> · {{ t('ضمائم', 'Attachments') }}: {{ num(selected.attachments) }}</template>
      </p>
      <p v-if="selected.note" class="small">{{ selected.note }}</p>
      <p v-if="selected.files?.length" class="small">{{ t('تصاویر ضمائم', 'Scans') }}:
        <template v-for="f in selected.files" :key="f.id">
          <button type="button" class="tr-link" @click="openFile(apiBase, token, selected!.id, f.id)">{{ f.fileName }}</button>
          <span class="muted">({{ sizeText(f.size, fa) }})</span>
        </template>
      </p>
      <!-- Payments against the request (answer to Q36): endorsed received cheques. -->
      <div v-if="selected.payments?.length" class="small">
        <strong>{{ t('پرداخت‌ها', 'Payments') }}</strong>
        <ul>
          <li v-for="p in selected.payments" :key="p.key">
            <span class="num">{{ p.date }}</span> – {{ p.kind === 'EndorsedCheque' ? t('خرج چک دریافتی', 'Endorsed received cheque') : p.kind }} {{ p.reference }} –
            <span class="num">{{ money(p.amount) }}</span> <span class="muted">({{ p.userId }})</span>
          </li>
        </ul>
        <span>{{ t(`جمع پرداخت ${money(selected.paidAmount)} – مانده ${money(selected.amount - selected.paidAmount)}`, `Paid ${money(selected.paidAmount)} – left ${money(selected.amount - selected.paidAmount)}`) }}</span>
      </div>
      <!-- The row's actions again, so a phone need not scroll the table sideways (ADR 0006; approval on the phone, QM1). -->
      <div v-if="selected.state === 'Registered' || selected.state === 'PendingApproval' || selected.state === 'Returned'" class="tr-buttons">
        <button v-if="selected.state === 'Registered'" type="button" @click="emit('edit', selected.id, true)">{{ t('تعیین نحوه پرداخت', 'Set payment method') }}</button>
        <button v-if="selected.state === 'PendingApproval'" type="button" @click="change(selected, 'approve')">{{ t('تایید پرداخت', 'Approve for payment') }}</button>
        <button type="button" class="tr-secondary" @click="emit('edit', selected.id, false)">{{ selected.state === 'Returned' ? t('اصلاح و ثبت دوباره', 'Correct and register again') : t('اصلاح', 'Correct') }}</button>
      </div>
      <p v-if="selected.returnReason && selected.state === 'Returned'" class="tr-msg warning">{{ t('علت عودت', 'Reason for returning') }}: {{ selected.returnReason }}
        <span class="muted small">({{ selected.returnedBy }})</span></p>
      <p v-if="selected.cancelReason" class="tr-msg error">{{ t('علت ابطال', 'Reason') }}: {{ selected.cancelReason }}</p>
      <div v-if="['Registered', 'PendingApproval', 'Returned', 'Approved'].includes(selected.state) && !selected.paidAmount" class="tr-buttons">
        <template v-if="!cancel.open">
          <button v-if="selected.state === 'Registered' || selected.state === 'PendingApproval'" type="button" class="tr-secondary" @click="ask('return')">{{ t('عودت به درخواست کننده', 'Return to the requester') }}</button>
          <button type="button" class="tr-secondary" @click="ask('cancel')">{{ t('ابطال درخواست', 'Cancel request') }}</button>
        </template>
        <template v-else>
          <label style="flex: 1; min-width: 12rem">{{ cancel.what === 'return' ? t('علت عودت', 'Reason for returning') : t('علت ابطال', 'Reason') }} <input v-model="cancel.reason" maxlength="500" /></label>
          <button type="button" @click="change(selected, cancel.what)">{{ cancel.what === 'return' ? t('تایید عودت', 'Return') : t('تایید ابطال', 'Confirm') }}</button>
          <button type="button" class="tr-secondary" @click="cancel.open = false">{{ t('انصراف', 'Back') }}</button>
        </template>
      </div>
    </section>
  </div>
</template>

<style scoped src="./requests.css"></style>
<style scoped>
.tr-actions { white-space: nowrap; }
</style>
