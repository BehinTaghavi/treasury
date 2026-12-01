<script setup lang="ts">
/**
 * «فهرست برگ‌های پرداخت»: the payment sheets of a year, newest first, of one kind or all, each with its latest status (owner, 30 Nov 2026). Opening a sheet shows its cheques or notes (the
 * Sayad tick and the hand-over of each cheque), its voucher with the treasurer's «تایید سند», and prints the sheet again.
 */
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { createApi, formatAmount, searchKey, todayJalali, translate, type Locale } from '@treasury/ui-kit'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'
import { useLookups } from '@treasury/cashflow-ui/lookups'
import VoucherTable, { type Voucher } from '@treasury/cashflow-ui/VoucherTable.vue'
import IssuedInstruments from './IssuedInstruments.vue'
import PaymentPrint from './PaymentPrint.vue'
import { issuedStateNames, sheetNames, type PaymentSheet } from './payments'

/** `kind`: the kind of sheet the list starts with — under a payment form, that form's kind (owner, 30 Nov 2026); empty: all. */
const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; fiscalYear?: number; refreshKey?: number; kind?: string }>(),
  { apiBase: '', locale: 'fa', token: undefined, fiscalYear: undefined, refreshKey: 0, kind: '' })
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const money = (n: number) => formatAmount(n, props.locale)
const num = (n: number) => (fa.value ? n.toLocaleString('fa-IR', { useGrouping: false }) : String(n))
const L = useLookups(api)
const thisYear = Number(todayJalali().slice(0, 4))
const year = ref(String(props.fiscalYear ?? thisYear))
const yearChoices = computed<Choice[]>(() => Array.from({ length: 6 }, (_, i) => thisYear - 4 + i).map(y => ({ value: String(y), label: num(y) })))
const kind = ref(props.kind)
const kindChoices = computed<Choice[]>(() => Object.entries(sheetNames).map(([value, [f, e]]) => ({ value, label: fa.value ? f : e })))
const search = ref('')
const sheets = ref<PaymentSheet[]>([])
const open = ref<PaymentSheet | null>(null)
const voucher = ref<Voucher | null>(null)
/** Vouchers of the cheques' own steps: the draw from a backup account at delivery (QE4) and a cancellation (QE12). */
const steps = ref<{ instrumentId: string; voucher: Voucher }[]>([])
const busy = ref(false)
const printing = ref(false)
const message = ref<{ kind: 'error' | 'ok'; text: string } | null>(null)
const accountTitle = (id: string | null) => { const a = L.bankAccounts.value.find(x => x.id === id); return a ? L.accountTitle(a) : '' }
const department = (id: string | null) => L.departments.value.find(d => d.id === id)?.name ?? ''
const shown = computed(() => {
  const key = searchKey(search.value)
  return key ? sheets.value.filter(s => searchKey(`${s.number} ${s.requestNumber} ${s.beneficiaryName} ${s.beneficiaryDetailCode} ${s.purpose}`).includes(key)) : sheets.value
})

/**
 * «آخرین وضعیت» of a sheet (owner, 30 Nov 2026): its cheques or notes counted by their latest state («۲ تحویل شده به ذینفع، ۱ ابطال شده»);
 * a cash or transfer sheet is paid when it is saved.
 */
function status(s: PaymentSheet): string {
  if (!s.instrumentStatuses?.length) return t('پرداخت شده', 'Paid')
  const counts = new Map<string, number>()
  for (const x of s.instrumentStatuses) counts.set(x.state, (counts.get(x.state) ?? 0) + 1)
  return [...counts].map(([state, n]) => {
    const name = issuedStateNames[state] ? (fa.value ? issuedStateNames[state]![0] : issuedStateNames[state]![1]) : state
    return s.instrumentStatuses!.length > 1 ? `${num(n)} ${name}` : name
  }).join(fa.value ? '، ' : ', ')
}
async function load() {
  const q = new URLSearchParams({ year: year.value })
  if (kind.value) q.set('kind', kind.value)
  const r = await api.get<PaymentSheet[]>(`/api/cashflow/payments?${q}`)
  if (r.ok) sheets.value = r.value
  else message.value = { kind: 'error', text: translate(r.code, props.locale) }
}
async function show(s: PaymentSheet) {
  printing.value = false
  const [d, v] = await Promise.all([api.get<PaymentSheet>(`/api/cashflow/payments/${s.id}`), api.get<Voucher>(`/api/cashflow/payments/${s.id}/voucher`)])
  open.value = d.ok ? d.value : null
  voucher.value = v.ok ? v.value : null
  const items = open.value?.instruments ?? []
  const found = await Promise.all(items.map(async i => {
    const r = await api.get<Voucher[]>(`/api/cashflow/instruments/${i.id}/vouchers`)
    return r.ok ? r.value.map(x => ({ instrumentId: i.id, voucher: x })) : []
  }))
  steps.value = found.flat()
}
async function confirmStep(instrumentId: string, step: number) {
  busy.value = true
  const r = await api.post<string>(`/api/cashflow/instruments/${instrumentId}/vouchers/${step}/confirm`, {})
  busy.value = false
  message.value = r.ok ? { kind: 'ok', text: t('سند تایید شد.', 'Voucher confirmed.') } : { kind: 'error', text: translate(r.code, props.locale) }
  if (open.value) await show(open.value)
}
async function confirm() {
  if (!open.value) return
  busy.value = true
  const r = await api.post<string>(`/api/cashflow/payments/${open.value.id}/voucher/confirm`, {})
  busy.value = false
  message.value = r.ok ? { kind: 'ok', text: t('سند تایید شد.', 'Voucher confirmed.') } : { kind: 'error', text: translate(r.code, props.locale) }
  await Promise.all([show(open.value), load()])
}
async function print() { printing.value = true; await nextTick(); window.print() }
/**
 * Owner's report no. 3 on the cloud treasury (30 Nov 2026), item 1: a double click on a row opens the payment sheet itself («فرم اصلی»),
 * as it is printed, under the list.
 */
const sheetBox = ref<HTMLElement | null>(null)
async function openSheet(s: PaymentSheet) {
  await show(s)
  printing.value = true
  await nextTick()
  sheetBox.value?.scrollIntoView({ block: 'start', behavior: 'smooth' })
}
watch([year, kind], () => { open.value = null; void load() })
watch(() => props.refreshKey, () => void load())
onMounted(async () => { await Promise.all([L.load(), load()]) })
</script>

<template>
  <div>
    <div class="tr-buttons">
      <label style="width: 9rem">{{ t('سال مالی', 'Fiscal year') }} <SearchSelect v-model="year" :options="yearChoices" :aria-label="t('سال مالی', 'Fiscal year')" /></label>
      <label style="width: 14rem">{{ t('نوع برگ', 'Kind of sheet') }} <SearchSelect v-model="kind" :options="kindChoices" :empty-label="t('همه', 'All')" :aria-label="t('نوع برگ', 'Kind of sheet')" /></label>
      <label style="flex: 1; min-width: 14rem">{{ t('جستجو (شماره برگ یا درخواست، ذینفع، بابت)', 'Search (sheet or request no., beneficiary, purpose)') }} <input v-model="search" /></label>
    </div>
    <p v-if="message" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>
    <div class="tr-scroll">
      <table class="tr-table">
        <thead>
          <tr><th>{{ t('نوع برگ', 'Kind') }}</th><th>{{ t('شماره', 'No.') }}</th><th>{{ t('تاریخ', 'Date') }}</th><th>{{ t('درخواست وجه', 'Request') }}</th>
            <th>{{ t('ذینفع', 'Beneficiary') }}</th><th>{{ t('بابت', 'Purpose') }}</th><th>{{ t('مبلغ', 'Amount') }}</th><th>{{ t('فقره', 'Items') }}</th><th>{{ t('آخرین وضعیت', 'Latest status') }}</th><th>{{ t('سند', 'Voucher') }}</th></tr>
        </thead>
        <tbody>
          <tr v-for="s in shown" :key="s.id" :class="['clickable', { selected: open?.id === s.id }]" :title="t('دوبار کلیک: باز کردن برگ پرداخت', 'Double click: open the payment sheet')"
              @click="show(s)" @dblclick="openSheet(s)">
            <td>{{ fa ? sheetNames[s.kind][0] : sheetNames[s.kind][1] }}</td><td class="num">{{ num(s.number) }}</td><td class="num">{{ s.date }}</td>
            <td class="num">{{ num(s.requestNumber) }}</td><td>{{ s.beneficiaryName }}</td><td class="small">{{ s.purpose }}</td>
            <td class="num">{{ money(s.total) }} {{ s.currency }}</td><td class="num">{{ s.kind === 'Cash' || s.kind === 'Transfer' ? '—' : num(s.instrumentCount) }}</td>
            <td class="small">{{ status(s) }}</td>
            <td><span :class="['tr-tag', s.voucherConfirmed ? 'current' : 'later']">{{ s.voucherConfirmed ? t('تایید شده', 'Confirmed') : t('پیش‌نویس', 'Draft') }}</span></td>
          </tr>
          <tr v-if="!shown.length"><td colspan="10" class="muted">{{ t('برگ پرداختی ثبت نشده است.', 'No payment sheet yet.') }}</td></tr>
        </tbody>
      </table>
    </div>

    <p class="muted small" style="margin: .4rem 0 0">{{ t('با یک کلیک جزئیات و سند برگ زیر فهرست می‌آید؛ با دوبار کلیک خود برگ پرداخت نمایش داده می‌شود.', 'One click shows the details and voucher under the list; a double click shows the payment sheet itself.') }}</p>
    <fieldset v-if="open" ref="sheetBox" class="tr-block" style="margin-top: .75rem">
      <legend>{{ t(`${sheetNames[open.kind][0]} شمارهٔ ${num(open.number)}`, `${sheetNames[open.kind][1]} no. ${open.number}`) }}</legend>
      <p class="small">{{ t(`درخواست وجه ${num(open.requestNumber)} – ${open.beneficiaryName} – ${open.purpose} – ثبت ${open.recordedBy}`,
        `Request ${open.requestNumber} – ${open.beneficiaryName} – ${open.purpose} – by ${open.recordedBy}`) }}</p>
      <IssuedInstruments v-if="open.instruments?.length" :lines="open.instruments" :api-base="apiBase" :locale="locale" :token="token" :account-title="accountTitle" @changed="show(open!)" />
      <VoucherTable v-if="voucher" :voucher="voucher" :locale="locale" :account-name="L.accountName" can-confirm :busy="busy" @confirm="confirm" />
      <VoucherTable v-for="s in steps" :key="s.instrumentId + s.voucher.step" :voucher="s.voucher" :locale="locale" :account-name="L.accountName" can-confirm :busy="busy"
                    @confirm="confirmStep(s.instrumentId, s.voucher.step)" />
      <div class="tr-buttons" style="margin-top: .6rem">
        <button type="button" class="tr-secondary" @click="print">{{ t('چاپ برگ پرداخت', 'Print sheet') }}</button>
        <button type="button" class="tr-secondary" @click="open = null">{{ t('بستن', 'Close') }}</button>
      </div>
      <PaymentPrint v-if="printing" :api="api" :api-base="apiBase" :sheet="open" :locale="locale" :account-title="accountTitle"
                    :desk-name="L.desks.value.find(d => d.id === open!.cashDeskId)?.name ?? ''" :department-name="department(open.departmentId)" />
    </fieldset>
  </div>
</template>

<style scoped src="@treasury/cashflow-ui/forms.css"></style>
