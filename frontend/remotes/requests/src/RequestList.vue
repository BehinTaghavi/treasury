<script setup lang="ts">
/**
 * Payment requests of a fiscal year, in one of four lists (owner, 29 Nov 2026):
 * - `method`: registered by requesters and waiting for the treasurer, who opens each one with «تعیین نحوه پرداخت»;
 * - `pending`: «فهرست درخواستهای وجه در حال تایید», where a person allowed to approve presses «تایید»;
 * - `approved`: «فهرست درخواست وجه های تایید شده جهت پرداخت», the requests treasury is to pay, sorted by payment method and then
 *   priority (manual), or by priority alone; the approval can be taken back while nothing is paid;
 * - `returned`: returned by the treasurer to the requester with the reason (QD4), to be corrected and registered again;
 * - `all`: every request, with a choice of state.
 * A request that is not paid is cancelled («ابطال») with a reason; one not yet approved is returned («عودت») with a reason.
 * `refreshKey` reloads the list (a request saved on the form above it); `highlightId` marks that request's row.
 * Owner's report no. 3 on the cloud treasury (30 Nov 2026): a double click on a row opens the request on its form (item 1; read-only once
 * approved); the column «پرداخت جمعی» shows the requests that have main beneficiaries (item 9); the list is easier to read — larger
 * rows, a header that stays in view while the list scrolls inside its frame, alternate shading (item 11).
 */
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { createApi, formatAmount, searchKey, todayJalali, translate, type Locale } from '@treasury/ui-kit'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'
import { methods, priorityText, stateNames, useLookups } from './lookups'
import { openFile, sizeText, type RequestFile } from './files'
import VoiceInput from '@treasury/ui-kit/VoiceInput.vue'

interface Request {
  id: string; number: number; date: string; requesterName: string; beneficiaryName: string; beneficiaryDetailCode: string; purposeGroupName: string
  purpose: string; reference1: string | null; amount: number; currency: string; method: string | null; priority: number; transferAccount: string | null
  cardNumber: string | null; payFromKind: string | null; payFromId: string | null; dueDate: string | null; hasMainBeneficiaries: boolean
  attachments: number; note: string | null; state: string; recordedBy: string; approvedBy: string | null; cancelReason: string | null; version: number
  files: RequestFile[] | null
  paymentSetBy: string | null; returnReason: string | null; returnedBy: string | null
  paidAmount: number; payments: { key: string; kind: string; reference: string | null; amount: number; date: string; userId: string }[] | null
  /** «ثبت انتقال (خرج چک)»: the received cheque the request hands on (owner, 19 Nov 2026). */
  cheque: { instrumentId: string; number: string; dueDate: string | null; payerName: string; bankName: string | null; sayadId: string | null } | null
  /** «نقل و انتقال بین بانک‌های شرکت»: the receiving account; such a request is registered by the treasurer and not returned (QJ1). */
  transferToAccountId: string | null
}

type Mode = 'all' | 'method' | 'pending' | 'approved' | 'returned'
/** `refreshKey` reloads the list (a request saved on the form above it); `highlightId` marks that request's row. */
const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; fiscalYear?: number; mode?: Mode
  refreshKey?: number; highlightId?: string | null }>(),
  { apiBase: '', locale: 'fa', token: undefined, fiscalYear: undefined, mode: 'all', refreshKey: 0, highlightId: null })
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
// Owner's report of 28 Nov 2026, item 9: by priority (1 the highest), then date, as the server sends it; by method as an option.
const order = ref('priority')
const orderChoices = computed<Choice[]>(() => [
  { value: 'priority', label: t('اولویت، سپس تاریخ', 'Priority, then date') },
  { value: 'method', label: t('نوع پرداخت، سپس اولویت', 'Payment method, then priority') },
])
const methodRank = (m: string | null) => methods.findIndex(x => x.value === m)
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
  if (approved.value && order.value === 'method') {
    list = [...list].sort((a, b) => methodRank(a.method) - methodRank(b.method) || a.priority - b.priority || a.date.localeCompare(b.date) || a.number - b.number)
  }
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

/** Cancelling («ابطال») or returning to the requester («عودت», QD4) asks for the reason first. */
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
watch(() => props.refreshKey, () => { void load() })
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

    <p class="muted small tr-list-hint">{{ t('با یک کلیک جزئیات درخواست زیر فهرست می‌آید؛ با دوبار کلیک فرم درخواست باز می‌شود.', 'One click shows the details under the list; a double click opens the request form.') }}</p>
    <div class="tr-scroll tr-list-frame">
      <table class="tr-table tr-list">
        <thead>
          <tr>
            <th>{{ t('شماره', 'No.') }}</th><th>{{ t('تاریخ', 'Date') }}</th><th>{{ t('درخواست کننده', 'Requester') }}</th><th>{{ t('ذینفع', 'Beneficiary') }}</th>
            <th>{{ t('بابت', 'Purpose') }}</th><th :title="t('ذینفعان اصلی دارد', 'Has main beneficiaries')">{{ t('پرداخت جمعی', 'Collective') }}</th>
            <th>{{ t('نوع پرداخت', 'Method') }}</th><th>{{ t('مبلغ', 'Amount') }}</th><th>{{ t('اولویت', 'Priority') }}</th>
            <th>{{ t('وضعیت', 'State') }}</th><th />
          </tr>
        </thead>
        <tbody>
          <tr v-for="r in shown" :key="r.id" :class="['clickable', { cancelled: r.state === 'Cancelled', selected: selected?.id === r.id, fresh: highlightId === r.id }]"
              :title="t('دوبار کلیک: باز کردن فرم درخواست', 'Double click: open the request form')" @click="selected = r" @dblclick="emit('edit', r.id, false)">
            <td class="num">{{ num(r.number) }}</td>
            <td class="num">{{ r.date }}</td>
            <td>{{ r.requesterName }}</td>
            <!-- A transfer between the company's own accounts (answer to Q82) names the receiving bank account in place of a beneficiary. -->
            <td><span v-if="r.method === 'OwnAccountTransfer'" class="muted small">{{ t('حساب مقصد (انتقال گیرنده):', 'Receiving account:') }} </span>{{ r.beneficiaryName }}
              <span class="muted small">{{ r.beneficiaryDetailCode }}</span></td>
            <td>{{ r.purpose }} <span class="muted small">{{ r.purposeGroupName }}</span> <span v-if="r.files?.length" class="tr-tag" :title="t('تصاویر ضمائم', 'Scans')">📎 {{ num(r.files.length) }}</span></td>
            <td class="tr-mark"><span v-if="r.hasMainBeneficiaries" class="tr-tag later" :title="t('ذینفعان اصلی دارد', 'Has main beneficiaries')">✓ {{ t('دارد', 'yes') }}</span></td>
            <td :class="{ muted: !r.method }">{{ methodName(r.method) }}
              <div v-if="r.cheque" class="muted small">{{ t('چک', 'cheque') }} <span class="num">{{ r.cheque.number }}</span> · {{ t('سررسید', 'due') }} <span class="num">{{ r.cheque.dueDate }}</span></div>
            </td>
            <td class="num">{{ money(r.amount) }} <span v-if="r.currency !== 'IRR'">{{ r.currency }}</span>
              <div v-if="r.paidAmount && r.state !== 'Paid'" class="muted small">{{ t(`پرداخت‌شده ${money(r.paidAmount)} – مانده ${money(r.amount - r.paidAmount)}`, `paid ${money(r.paidAmount)} – left ${money(r.amount - r.paidAmount)}`) }}</div></td>
            <td :class="['num', { urgent: r.priority === 1 }]">{{ priorityText(r.priority, fa) }}</td>
            <td><span :class="['tr-tag', r.state === 'Approved' ? 'current' : r.state === 'Cancelled' ? 'cancelled' : r.state === 'Registered' ? 'later' : '']">{{ stateName(r.state) }}</span></td>
            <td class="tr-actions" @click.stop>
              <button v-if="r.state === 'Registered'" type="button" class="tr-link" @click="emit('edit', r.id, true)">{{ t('تعیین نحوه پرداخت', 'Set payment method') }}</button>
              <button v-if="r.state === 'Registered' || r.state === 'PendingApproval' || r.state === 'Returned'" type="button" class="tr-link" @click="emit('edit', r.id, false)">{{ t('اصلاح', 'Correct') }}</button>
              <button v-if="r.state === 'PendingApproval'" type="button" class="tr-link" @click="change(r, 'approve')">{{ t('تایید', 'Approve') }}</button>
              <button v-if="r.state === 'Approved' && !r.paidAmount" type="button" class="tr-link" @click="change(r, 'withdraw-approval')">{{ t('برداشتن تایید', 'Withdraw approval') }}</button>
            </td>
          </tr>
          <tr v-if="!shown.length"><td colspan="11" class="muted">{{ emptyText }}</td></tr>
        </tbody>
        <tfoot v-if="totals.length">
          <tr><td colspan="7"><strong>{{ t('جمع (بدون ابطال‌شده‌ها)', 'Total (without cancelled)') }}</strong></td>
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
        <template v-if="selected.cheque"> · {{ t('چک دریافتی', 'Received cheque') }}: <span class="num">{{ selected.cheque.number }}</span><template v-if="selected.cheque.bankName"> {{ selected.cheque.bankName }}</template>
          · {{ t('تاریخ سررسید چک', 'Cheque due') }}: <span class="num">{{ selected.cheque.dueDate }}</span> · {{ t('واگذارنده چک', 'Given by') }}: {{ selected.cheque.payerName }}</template>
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
            <span class="num">{{ p.date }}</span> – {{ p.kind === 'EndorsedCheque' ? t('ثبت انتقال (خرج) چک یا سفتهٔ دریافتی', 'Transferred (endorsed) received cheque or note') : p.kind }} {{ p.reference }} –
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
          <button v-if="(selected.state === 'Registered' || selected.state === 'PendingApproval') && !selected.transferToAccountId" type="button" class="tr-secondary" @click="ask('return')">{{ t('عودت به درخواست کننده', 'Return to the requester') }}</button>
          <button type="button" class="tr-secondary" @click="ask('cancel')">{{ t('ابطال درخواست', 'Cancel request') }}</button>
        </template>
        <template v-else>
          <label style="flex: 1; min-width: 12rem">{{ cancel.what === 'return' ? t('علت عودت', 'Reason for returning') : t('علت ابطال', 'Reason') }} <VoiceInput v-model="cancel.reason" :locale="locale" /></label>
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
/* Report no. 3, item 11: readable rows, the header stays in view while the list scrolls in its frame. */
.tr-list-hint { margin: .5rem 0 0; }
.tr-list-frame { max-height: 32rem; overflow: auto; border: 1px solid #d9e2ec; border-radius: 8px; margin-top: .4rem; }
.tr-list { margin-top: 0; font-size: .9rem; }
.tr-list thead th { position: sticky; top: 0; z-index: 1; background: #243b53; color: #fff; font-weight: 600; white-space: nowrap; }
.tr-list tbody tr:nth-child(even) td { background: #f8fafc; }
.tr-list tbody tr.selected td { background: #dbe7fb; }
.tr-list td { padding: .55rem .6rem; line-height: 1.6; }
.tr-list tfoot td { position: sticky; bottom: 0; background: #f1f5f9; }
.tr-mark { text-align: center; }
.urgent { color: #c81e1e; font-weight: 600; }
tr.fresh td { background: #ecfdf3; }
</style>
