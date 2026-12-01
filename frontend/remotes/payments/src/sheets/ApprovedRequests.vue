<script setup lang="ts">
/**
 * «درخواست‌های وجه آماده پرداخت» (new-version manual «فهرست درخواست وجه های تایید شده جهت پرداخت»): the requests approved for payment,
 * sorted by payment method and then priority (or by priority alone), filtered by the kind of payment. Clicking a row shows the request in
 * full; «پرداخت» opens the form of its method (cheque, cash, note, or transfer and card to card) with the request already filled in.
 */
import { computed, onMounted, ref, watch } from 'vue'
import { createApi, formatAmount, searchKey, todayJalali, translate, type Locale } from '@treasury/ui-kit'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'
import { useLookups } from '@treasury/cashflow-ui/lookups'
import { kindOf, methodNames, remainingOf, sheetNames, useApproved, type PaidRequest, type SheetKind } from './payments'

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; fiscalYear?: number }>(),
  { apiBase: '', locale: 'fa', token: undefined, fiscalYear: undefined })
const emit = defineEmits<{ pay: [kind: SheetKind, requestId: string] }>()
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const money = (n: number) => formatAmount(n, props.locale)
const num = (n: number) => (fa.value ? n.toLocaleString('fa-IR', { useGrouping: false }) : String(n))
const L = useLookups(api)
const A = useApproved(api)

const thisYear = Number(todayJalali().slice(0, 4))
const year = ref(String(props.fiscalYear ?? thisYear))
const yearChoices = computed<Choice[]>(() => Array.from({ length: 6 }, (_, i) => thisYear - 4 + i).map(y => ({ value: String(y), label: num(y) })))
const kind = ref('')
const kindChoices = computed<Choice[]>(() => [
  { value: 'Cheques', label: t('چک (روز، مدت‌دار، انتظامی)', 'Cheques') }, { value: 'Cash', label: t('نقدی (صندوق)', 'Cash') },
  { value: 'Notes', label: t('سفته (عادی، انتظامی)', 'Notes') }, { value: 'Transfer', label: t('نقل و انتقال، کارت به کارت', 'Transfer, card to card') },
])
const order = ref('method')
const orderChoices = computed<Choice[]>(() => [
  { value: 'method', label: t('نوع پرداخت، سپس اولویت', 'Payment method, then priority') }, { value: 'priority', label: t('اولویت', 'Priority') },
])
const search = ref('')
const selected = ref<PaidRequest | null>(null)
const method = (m: string) => (methodNames[m] ? (fa.value ? methodNames[m][0] : methodNames[m][1]) : m)
const department = (id: string | null) => L.departments.value.find(d => d.id === id)?.name ?? ''
const payFrom = (r: PaidRequest) => {
  if (!r.payFromId) return ''
  if (r.payFromKind === 'CashDesk') return L.desks.value.find(d => d.id === r.payFromId)?.name ?? ''
  const a = L.bankAccounts.value.find(x => x.id === r.payFromId)
  return a ? L.accountTitle(a) : ''
}
const shown = computed(() => {
  const key = searchKey(search.value)
  let list = A.approved.value.filter(r => !kind.value || kindOf(r.method) === kind.value)
  if (key) list = list.filter(r => searchKey(`${r.number} ${r.requesterName} ${r.beneficiaryName} ${r.beneficiaryDetailCode} ${r.purpose} ${r.purposeGroupName}`).includes(key))
  if (order.value === 'priority') list = [...list].sort((a, b) => a.priority - b.priority || a.number - b.number)
  return list
})
const totals = computed(() => {
  const by = new Map<string, number>()
  for (const r of shown.value) by.set(r.currency, (by.get(r.currency) ?? 0) + remainingOf(r))
  return [...by.entries()]
})
function pay(r: PaidRequest) {
  const k = kindOf(r.method)
  if (k) emit('pay', k, r.id)
}
watch(year, () => { selected.value = null; void A.load(year.value) })
onMounted(async () => { await Promise.all([L.load(), A.load(year.value)]) })
</script>

<template>
  <div>
    <div class="tr-buttons">
      <label style="width: 9rem">{{ t('سال مالی', 'Fiscal year') }} <SearchSelect v-model="year" :options="yearChoices" :aria-label="t('سال مالی', 'Fiscal year')" /></label>
      <label style="width: 14rem">{{ t('نوع پرداخت', 'Kind of payment') }}
        <SearchSelect v-model="kind" :options="kindChoices" :empty-label="t('همه', 'All')" :aria-label="t('نوع پرداخت', 'Kind of payment')" /></label>
      <label style="width: 15rem">{{ t('مرتب‌سازی', 'Sort by') }} <SearchSelect v-model="order" :options="orderChoices" :aria-label="t('مرتب‌سازی', 'Sort by')" /></label>
      <label style="flex: 1; min-width: 14rem">{{ t('جستجو (شماره، درخواست کننده، ذینفع، بابت)', 'Search (number, requester, beneficiary, purpose)') }} <input v-model="search" /></label>
    </div>
    <p v-if="A.error.value" class="tr-msg error" role="status">{{ translate(A.error.value, locale) }}</p>
    <div class="tr-scroll">
      <table class="tr-table">
        <thead>
          <tr>
            <th>{{ t('شماره', 'No.') }}</th><th>{{ t('تاریخ', 'Date') }}</th><th>{{ t('درخواست کننده', 'Requester') }}</th><th>{{ t('ذینفع', 'Beneficiary') }}</th>
            <th>{{ t('نوع پرداخت', 'Method') }}</th><th>{{ t('بابت', 'Purpose') }}</th><th>{{ t('مبلغ', 'Amount') }}</th><th>{{ t('مانده', 'Remaining') }}</th>
            <th>{{ t('ارز', 'Currency') }}</th><th>{{ t('اولویت', 'Priority') }}</th><th>{{ t('تایید درخواست', 'Approved') }}</th><th />
          </tr>
        </thead>
        <tbody>
          <!-- Owner's report no. 3 on the cloud treasury, item 1: a double click opens the form that pays the request. -->
          <tr v-for="r in shown" :key="r.id" :class="['clickable', { selected: selected?.id === r.id }]" :title="t('دوبار کلیک: باز کردن فرم پرداخت', 'Double click: open the payment form')"
              @click="selected = r" @dblclick="kindOf(r.method) && pay(r)">
            <td class="num">{{ num(r.number) }}</td><td class="num">{{ r.date }}</td><td>{{ r.requesterName }}</td><td>{{ r.beneficiaryName }}</td>
            <td><span class="tr-tag">{{ method(r.method) }}</span></td><td class="small">{{ r.purpose }}</td>
            <td class="num">{{ money(r.amount) }}</td><td class="num"><strong>{{ money(remainingOf(r)) }}</strong></td><td>{{ r.currency }}</td>
            <td class="num">{{ num(r.priority) }}</td><td><input type="checkbox" checked disabled :aria-label="t('تایید شده', 'Approved')" /></td>
            <td>
              <button v-if="kindOf(r.method)" type="button" @click.stop="pay(r)">{{ t('پرداخت', 'Pay') }}</button>
              <span v-else class="muted small">{{ t('فرم آن بعداً ساخته می‌شود', 'Form to come') }}</span>
            </td>
          </tr>
          <tr v-if="!shown.length"><td colspan="12" class="muted">{{ t('درخواست تایید شده‌ای برای پرداخت نیست.', 'No request is waiting for payment.') }}</td></tr>
        </tbody>
        <tfoot v-if="totals.length">
          <tr><td colspan="7"><strong>{{ t(`جمع مانده (${num(shown.length)} درخواست)`, `Total remaining (${shown.length} requests)`) }}</strong></td>
            <td colspan="5"><span v-for="[c, s] in totals" :key="c" class="tr-tag num">{{ money(s) }} {{ c }}</span></td></tr>
        </tfoot>
      </table>
    </div>

    <fieldset v-if="selected" class="tr-detail">
      <legend>{{ t(`درخواست وجه شمارهٔ ${num(selected.number)}`, `Payment request no. ${selected.number}`) }}</legend>
      <label>{{ t('تاریخ', 'Date') }} <span class="tr-box num">{{ selected.date }}</span></label>
      <label>{{ t('درخواست کننده', 'Requester') }} <span class="tr-box">{{ selected.requesterName }}</span></label>
      <label>{{ t('واحد درخواست کننده', 'Department') }} <span class="tr-box">{{ department(selected.requesterDepartmentId ?? selected.departmentId) || '—' }}</span></label>
      <label>{{ t('مرکز هزینه', 'Cost centre') }} <span class="tr-box num">{{ selected.costCenterCode ?? '—' }}</span></label>
      <label class="wide">{{ t('ذینفع', 'Beneficiary') }} <span class="tr-box">{{ selected.beneficiaryName }} ({{ selected.beneficiaryDetailCode }})</span></label>
      <label>{{ t('گروه بابت', 'Purpose group') }} <span class="tr-box">{{ selected.purposeGroupName }}</span></label>
      <label class="wide">{{ t('بابت', 'Purpose') }} <span class="tr-box">{{ selected.purpose }}</span></label>
      <label>{{ t('عطف ۱', 'Reference 1') }} <span class="tr-box">{{ selected.reference1 ?? '—' }}</span></label>
      <label>{{ t('عطف ۲', 'Reference 2') }} <span class="tr-box">{{ selected.reference2 ?? '—' }}</span></label>
      <label>{{ t('نوع پرداخت', 'Method') }} <span class="tr-box">{{ method(selected.method) }}</span></label>
      <label>{{ t('پرداخت از محل', 'Pay from') }} <span class="tr-box">{{ payFrom(selected) || '—' }}</span></label>
      <label>{{ t('سررسید', 'Due date') }} <span class="tr-box num">{{ selected.dueDate ?? '—' }}</span></label>
      <label>{{ t('مبلغ / پرداخت شده', 'Amount / paid') }} <span class="tr-box num">{{ money(selected.amount) }} / {{ money(selected.paidAmount) }} {{ selected.currency }}</span></label>
      <label>{{ t('تعداد ضمائم', 'Attachments') }} <span class="tr-box num">{{ num(selected.attachments) }} – {{ t(`${num(selected.files?.length ?? 0)} اسکن`, `${selected.files?.length ?? 0} scans`) }}</span></label>
      <label v-if="selected.hasMainBeneficiaries">{{ t('پرداخت جمعی', 'Collective payment') }} <span class="tr-box">{{ t('ذینفعان اصلی دارد', 'Has main beneficiaries') }}</span></label>
      <label v-if="selected.note" class="wide3">{{ t('توضیحات', 'Remarks') }} <span class="tr-box">{{ selected.note }}</span></label>
      <div class="tr-buttons wide3">
        <button v-if="kindOf(selected.method)" type="button" @click="pay(selected)">{{ t(`پرداخت با ${fa ? sheetNames[kindOf(selected.method)!][0] : sheetNames[kindOf(selected.method)!][1]}`, 'Pay') }}</button>
        <button type="button" class="tr-secondary" @click="selected = null">{{ t('بستن', 'Close') }}</button>
      </div>
    </fieldset>
  </div>
</template>

<style scoped src="@treasury/cashflow-ui/forms.css"></style>
<style scoped>
.tr-detail { margin-top: .75rem; }
</style>
